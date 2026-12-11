import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { NgStyle } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { DecimalPipe, DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { AuthService } from '../auth/auth.service';
import { ToastService } from '../shared/services/toast.service';
import { NavbarComponent } from '../shared/components/navbar/navbar';
import { FooterComponent } from '../shared/components/footer/footer';
import { AvatarEditorComponent, AvatarPosition } from '../shared/components/avatar-editor/avatar-editor';
import { ProfileDto } from '../shared/models/auth.model';
import { friendlyHttpError } from '../shared/utils/error.util';
import { environment } from '../../environments/environment';

const ALLOWED_AVATAR_TYPES = ['image/jpeg', 'image/png', 'image/webp'];
const MAX_AVATAR_BYTES = 2 * 1024 * 1024;

@Component({
  selector: 'app-profile',
  imports: [FormsModule, DecimalPipe, DatePipe, NgStyle, NavbarComponent, FooterComponent, AvatarEditorComponent],
  templateUrl: './profile.html',
  styleUrl: './profile.scss',
})
export class ProfileComponent implements OnInit {
  private readonly http  = inject(HttpClient);
  private readonly toast = inject(ToastService);
  readonly auth          = inject(AuthService);

  readonly profile          = signal<ProfileDto | null>(null);
  readonly saving           = signal(false);
  readonly uploadingAvatar  = signal(false);
  readonly avatarPreviewUrl = signal<string | null>(null);
  readonly avatarFileError  = signal<string | null>(null);

  // Editor state
  readonly showEditor     = signal(false);
  readonly editorImageUrl = signal<string | null>(null);

  // Default avatar picker state
  readonly showAvatarPicker    = signal(false);
  readonly defaultAvatars      = signal<string[]>([]);
  readonly loadingDefaults     = signal(false);
  readonly savingDefaultAvatar = signal(false);

  readonly profileAvatarStyle = computed(() => {
    const p = this.profile();
    if (!p?.avatarUrl) return {};
    return avatarPositionStyle(64, p.avatarOffsetX, p.avatarOffsetY, p.avatarZoom);
  });

  readonly initials = computed(() =>
    (this.profile()?.username ?? '').charAt(0).toUpperCase()
  );

  // Form fields
  newUsername     = '';
  newAvatarUrl    = '';
  currentPassword = '';
  newPassword     = '';
  confirmPassword = '';

  ngOnInit(): void {
    this.loadProfile();
  }

  private async loadProfile(): Promise<void> {
    try {
      const p = await firstValueFrom(
        this.http.get<ProfileDto>(`${environment.identityUrl}/account/profile`),
      );
      this.profile.set(p);
      this.newUsername  = p.username;
      this.newAvatarUrl = p.avatarUrl ?? '';
    } catch {
      this.toast.error('Неуспешно зареждане на профила.');
    }
  }

  onAvatarFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file  = input.files?.[0];
    if (!file) return;

    if (file.size > MAX_AVATAR_BYTES) {
      this.avatarFileError.set('Файлът е прекалено голям. Максималният размер е 2 MB.');
      input.value = '';
      return;
    }
    if (!ALLOWED_AVATAR_TYPES.includes(file.type)) {
      this.avatarFileError.set('Неразрешен тип файл. Разрешени са JPEG, PNG и WebP.');
      input.value = '';
      return;
    }

    this.avatarFileError.set(null);

    const existing = this.avatarPreviewUrl();
    if (existing) URL.revokeObjectURL(existing);
    this.avatarPreviewUrl.set(URL.createObjectURL(file));

    void this.uploadAvatarFile(file, input);
  }

  private async uploadAvatarFile(file: File, input: HTMLInputElement): Promise<void> {
    if (this.uploadingAvatar()) return;
    this.uploadingAvatar.set(true);
    try {
      const formData = new FormData();
      formData.append('avatar', file);

      const result = await firstValueFrom(
        this.http.post<{ avatarUrl: string }>(
          `${environment.identityUrl}/account/profile/avatar`,
          formData,
        ),
      );

      this.newAvatarUrl = result.avatarUrl;
      // Open the position editor with the freshly uploaded image
      this.editorImageUrl.set(result.avatarUrl);
      this.showEditor.set(true);
    } catch (err: unknown) {
      this.toast.error(friendlyHttpError(err, 'Грешка при качване на аватар.'));
    } finally {
      const preview = this.avatarPreviewUrl();
      if (preview) URL.revokeObjectURL(preview);
      this.avatarPreviewUrl.set(null);
      this.uploadingAvatar.set(false);
      input.value = '';
    }
  }

  async onPositionSaved(_: AvatarPosition): Promise<void> {
    this.showEditor.set(false);
    this.editorImageUrl.set(null);
    this.toast.success('Позицията е запазена.');
    await this.auth.refreshProfile();
    await this.loadProfile();
  }

  async saveAvatar(): Promise<void> {
    if (this.saving()) return;
    this.saving.set(true);
    try {
      await firstValueFrom(
        this.http.put(`${environment.identityUrl}/account/profile/avatar`, { avatarUrl: this.newAvatarUrl || null }),
      );
      this.toast.success('Аватарът е обновен.');
      this.auth.refreshProfile();
      await this.loadProfile();
    } catch (err: unknown) {
      this.toast.error(friendlyHttpError(err, 'Грешка при запазване на аватар.'));
    } finally {
      this.saving.set(false);
    }
  }

  async openAvatarPicker(): Promise<void> {
    this.showAvatarPicker.set(true);
    if (this.defaultAvatars().length > 0) return;

    this.loadingDefaults.set(true);
    try {
      const urls = await firstValueFrom(
        this.http.get<string[]>(`${environment.identityUrl}/account/profile/default-avatars`),
      );
      this.defaultAvatars.set(urls);
    } catch {
      this.toast.error('Неуспешно зареждане на аватари.');
    } finally {
      this.loadingDefaults.set(false);
    }
  }

  closeAvatarPicker(): void {
    this.showAvatarPicker.set(false);
  }

  async pickDefaultAvatar(url: string): Promise<void> {
    if (this.savingDefaultAvatar()) return;
    this.savingDefaultAvatar.set(true);

    // Optimistic update
    const prev = this.profile();
    if (prev) this.profile.set({ ...prev, avatarUrl: url });

    try {
      await firstValueFrom(
        this.http.post(`${environment.identityUrl}/account/profile/avatar/default`, { avatarUrl: url }),
      );
      this.toast.success('Аватарът е сменен.');
      this.auth.refreshProfile();
      this.showAvatarPicker.set(false);
      await this.loadProfile();
    } catch (err: unknown) {
      // Revert on failure
      if (prev) this.profile.set(prev);
      this.toast.error(friendlyHttpError(err, 'Грешка при смяна на аватар.'));
    } finally {
      this.savingDefaultAvatar.set(false);
    }
  }

  async saveUsername(): Promise<void> {
    if (this.saving()) return;
    this.saving.set(true);
    try {
      await firstValueFrom(
        this.http.put(`${environment.identityUrl}/account/profile/username`, { username: this.newUsername }),
      );
      this.toast.success('Потребителското иmе е сменено.');
      this.auth.refreshProfile();
      await this.loadProfile();
    } catch (err: unknown) {
      this.toast.error(friendlyHttpError(err, 'Грешка при смяна на иmе.'));
    } finally {
      this.saving.set(false);
    }
  }

  async savePassword(): Promise<void> {
    if (this.saving()) return;
    if (this.newPassword !== this.confirmPassword) {
      this.toast.error('Новата парола и потвърждението не съвпадат.');
      return;
    }
    this.saving.set(true);
    try {
      await firstValueFrom(
        this.http.put(`${environment.identityUrl}/account/profile/password`, {
          currentPassword: this.currentPassword,
          newPassword:     this.newPassword,
        }),
      );
      this.toast.success('Паролата е сменена.');
      this.currentPassword = '';
      this.newPassword     = '';
      this.confirmPassword  = '';
    } catch (err: unknown) {
      this.toast.error(friendlyHttpError(err, 'Грешка при смяна на парола.'));
    } finally {
      this.saving.set(false);
    }
  }
}

/**
 * Computes the CSS [ngStyle] for an absolutely-positioned avatar img inside
 * a circle container of `size` × `size` pixels.
 * The coordinate space mirrors the 220px editor: offsetX/Y are pixels from the
 * circle's top-left, zoom is a percentage (100–250) of the 400px base width.
 */
export function avatarPositionStyle(
  size:    number,
  offsetX: number | null | undefined,
  offsetY: number | null | undefined,
  zoom:    number | null | undefined,
): Record<string, string> {
  // No crop data (default avatar or unedited upload) — fill and centre the circle.
  if (zoom == null && offsetX == null && offsetY == null) {
    return {
      position:          'absolute',
      width:             '100%',
      height:            '100%',
      left:              '0',
      top:               '0',
      'object-fit':      'cover',
      'object-position': 'center',
      'border-radius':   '0',
      'user-select':     'none',
    };
  }
  const z     = zoom    ?? 140;
  const ox    = offsetX ?? 0;
  const oy    = offsetY ?? 0;
  const scale = size / 220;
  const w     = (z / 100) * 400 * scale;
  return {
    position:        'absolute',
    width:           `${w}px`,
    height:          'auto',
    left:            `${ox * scale}px`,
    top:             `${oy * scale}px`,
    'border-radius': '0',
    'user-select':   'none',
  };
}
