import { DatePipe } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { AuthService } from '../../auth/auth.service';
import { DualControlRequestDto } from '../../shared/models/dual-control.models';
import { AdminUserSummary } from '../../shared/models/auth.models';
import { AdminUsersService } from '../../shared/services/admin-users.service';
import { extractErrorMessage } from '../../shared/utils/error-message';
import { DualControlService } from '../dual-control.service';

@Component({
  selector: 'app-dual-control-list',
  imports: [FormsModule, DatePipe],
  templateUrl: './dual-control-list.html',
  styleUrl: './dual-control-list.scss',
})
export class DualControlList implements OnInit {
  private readonly service = inject(DualControlService);
  private readonly adminUsers = inject(AdminUsersService);
  private readonly auth = inject(AuthService);

  readonly requests = signal<DualControlRequestDto[]>([]);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);

  // "Request a 2FA reset for a teammate" (SensitiveActionType.ResetAdminTotp) — for when a teammate
  // locked themselves out by losing both their authenticator and their backup codes. They approve
  // it themselves at their next login attempt via their still-valid pending token; see login.ts.
  readonly admins = signal<AdminUserSummary[]>([]);
  readonly showRequestReset = signal(false);
  readonly resetTargetId = signal('');
  readonly resetReason = signal('');
  readonly resetBusy = signal(false);
  readonly resetError = signal<string | null>(null);
  readonly resetSubmitted = signal(false);

  /** id -> readable admin, so the table can show names instead of raw GUIDs. */
  readonly adminsById = computed(() => new Map(this.admins().map((a) => [a.id, a])));

  /** id of the request currently showing its reauth-password prompt, or null. */
  readonly reauthingId = signal<string | null>(null);
  readonly reauthPassword = signal('');
  readonly reauthBusy = signal(false);

  readonly rejectingId = signal<string | null>(null);
  readonly rejectNote = signal('');

  async ngOnInit(): Promise<void> {
    await this.load();
    try {
      this.admins.set(await this.adminUsers.list());
    } catch {
      // Non-critical: only blocks the "request a teammate's reset" form below.
    }
  }

  startRequestReset(): void {
    this.showRequestReset.set(true);
    this.resetTargetId.set('');
    this.resetReason.set('');
    this.resetError.set(null);
    this.resetSubmitted.set(false);
  }

  cancelRequestReset(): void {
    this.showRequestReset.set(false);
  }

  async submitRequestReset(): Promise<void> {
    if (!this.resetTargetId() || !this.resetReason()) return;

    this.resetBusy.set(true);
    this.resetError.set(null);
    try {
      const payloadJson = JSON.stringify({ targetAdminUserId: this.resetTargetId() });
      await this.service.create('ResetAdminTotp', payloadJson, this.resetReason());
      this.resetSubmitted.set(true);
    } catch (err) {
      this.resetError.set(extractErrorMessage(err, 'Неуспешно подаване на заявката.'));
    } finally {
      this.resetBusy.set(false);
    }
  }

  requesterName(request: DualControlRequestDto): string {
    const admin = this.adminsById().get(request.requestedByAdminUserId);
    return admin ? `${admin.displayName} (${admin.email})` : request.requestedByAdminUserId;
  }

  /** True when the logged-in admin is the one who filed this request — they can never approve their
   *  own request (enforced server-side too), so the UI shouldn't offer a button that will just 409. */
  isOwnRequest(request: DualControlRequestDto): boolean {
    return request.requestedByAdminUserId === this.auth.adminId();
  }

  /** Raw payloadJson for most action types (no readable formatting built for those yet); a plain
   *  sentence for ResetAdminTotp, since that one names a specific teammate by id. */
  formattedPayload(request: DualControlRequestDto): string {
    if (request.actionType !== 'ResetAdminTotp') return request.payloadJson;

    try {
      const targetId = (JSON.parse(request.payloadJson) as { targetAdminUserId?: string }).targetAdminUserId;
      const target = targetId ? this.adminsById().get(targetId) : undefined;
      return target ? `Ресет на 2FA за ${target.displayName} (${target.email})` : request.payloadJson;
    } catch {
      return request.payloadJson;
    }
  }

  async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);
    try {
      this.requests.set(await this.service.listPending());
    } catch (err) {
      this.error.set(extractErrorMessage(err, 'Неуспешно зареждане на заявките.'));
    } finally {
      this.loading.set(false);
    }
  }

  startReauth(id: string): void {
    this.reauthingId.set(id);
    this.reauthPassword.set('');
    this.error.set(null);
  }

  cancelReauth(): void {
    this.reauthingId.set(null);
  }

  async confirmApprove(id: string): Promise<void> {
    this.reauthBusy.set(true);
    this.error.set(null);
    try {
      await this.auth.reauth(this.reauthPassword());
      await this.service.approve(id);
      this.reauthingId.set(null);
      await this.load();
    } catch (err) {
      this.error.set(extractErrorMessage(err, 'Неуспешно одобрение.'));
    } finally {
      this.reauthBusy.set(false);
    }
  }

  startReject(id: string): void {
    this.rejectingId.set(id);
    this.rejectNote.set('');
    this.error.set(null);
  }

  cancelReject(): void {
    this.rejectingId.set(null);
  }

  async confirmReject(id: string): Promise<void> {
    this.error.set(null);
    try {
      await this.service.reject(id, this.rejectNote());
      this.rejectingId.set(null);
      await this.load();
    } catch (err) {
      this.error.set(extractErrorMessage(err, 'Неуспешен отказ.'));
    }
  }
}
