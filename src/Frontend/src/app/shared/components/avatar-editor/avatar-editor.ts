import {
  Component, Input, Output, EventEmitter, OnInit,
  inject, signal, HostListener,
} from '@angular/core';
import { NgStyle } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { ToastService } from '../../services/toast.service';
import { environment } from '../../../../environments/environment';

export interface AvatarPosition {
  offsetX: number;
  offsetY: number;
  zoom:    number;
}

@Component({
  selector:    'app-avatar-editor',
  standalone:  true,
  imports:     [NgStyle],
  templateUrl: './avatar-editor.html',
  styleUrl:    './avatar-editor.scss',
})
export class AvatarEditorComponent implements OnInit {
  @Input({ required: true }) imageUrl!:     string;
  @Input()                   initialOffsetX = 0;
  @Input()                   initialOffsetY = 0;
  @Input()                   initialZoom    = 140;
  @Output() positionSaved = new EventEmitter<AvatarPosition>();

  private readonly http  = inject(HttpClient);
  private readonly toast = inject(ToastService);

  readonly zoom    = signal(140);
  readonly offsetX = signal(0);
  readonly offsetY = signal(0);
  readonly saving  = signal(false);

  // Sizes for the three scale previews
  readonly previewSizes = [64, 40, 28] as const;

  private naturalW  = 0;
  private naturalH  = 0;
  private dragging  = false;
  private dragStartX  = 0;
  private dragStartY  = 0;
  private dragStartOX = 0;
  private dragStartOY = 0;

  ngOnInit(): void {
    // Always start from neutral defaults — prevents saved crop coordinates
    // from a previous avatar bleeding into a freshly uploaded image.
    this.offsetX.set(0);
    this.offsetY.set(0);
    this.zoom.set(140);
  }

  onImageLoad(event: Event): void {
    const img      = event.target as HTMLImageElement;
    this.naturalW  = img.naturalWidth;
    this.naturalH  = img.naturalHeight;
    // If using default (0,0) offsets, center the image in the preview circle.
    if (this.offsetX() === 0 && this.offsetY() === 0) {
      const rW = this.renderedW;
      const rH = this.renderedH;
      this.offsetX.set(Math.round((220 - rW) / 2));
      this.offsetY.set(Math.round((220 - rH) / 2));
    }
    this.clamp();
  }

  // ── Drag ────────────────────────────────────────────────────────────────────

  onMouseDown(event: MouseEvent): void {
    this.dragging     = true;
    this.dragStartX   = event.clientX;
    this.dragStartY   = event.clientY;
    this.dragStartOX  = this.offsetX();
    this.dragStartOY  = this.offsetY();
    event.preventDefault();
  }

  @HostListener('window:mousemove', ['$event'])
  onMouseMove(event: MouseEvent): void {
    if (!this.dragging) return;
    this.offsetX.set(this.dragStartOX + (event.clientX - this.dragStartX));
    this.offsetY.set(this.dragStartOY + (event.clientY - this.dragStartY));
    this.clamp();
  }

  @HostListener('window:mouseup')
  onMouseUp(): void { this.dragging = false; }

  onTouchStart(event: TouchEvent): void {
    event.preventDefault();
    const t           = event.touches[0];
    this.dragging     = true;
    this.dragStartX   = t.clientX;
    this.dragStartY   = t.clientY;
    this.dragStartOX  = this.offsetX();
    this.dragStartOY  = this.offsetY();
  }

  onTouchMove(event: TouchEvent): void {
    if (!this.dragging) return;
    event.preventDefault();
    const t = event.touches[0];
    this.offsetX.set(this.dragStartOX + (t.clientX - this.dragStartX));
    this.offsetY.set(this.dragStartOY + (t.clientY - this.dragStartY));
    this.clamp();
  }

  onTouchEnd(): void { this.dragging = false; }

  // ── Zoom ────────────────────────────────────────────────────────────────────

  onZoomChange(value: number): void {
    this.zoom.set(value);
    this.clamp();
  }

  // ── Computed styles ──────────────────────────────────────────────────────────

  imageStyle(): Record<string, string> {
    const w = this.renderedW;
    return {
      position:        'absolute',
      width:            `${w}px`,
      height:           'auto',
      left:             `${this.offsetX()}px`,
      top:              `${this.offsetY()}px`,
      cursor:           this.dragging ? 'grabbing' : 'grab',
      'user-select':    'none',
      'border-radius':  '0',
    };
  }

  previewStyle(size: number): Record<string, string> {
    const scale = size / 220;
    const w     = this.renderedW * scale;
    return {
      position:        'absolute',
      width:            `${w}px`,
      height:           'auto',
      left:             `${this.offsetX() * scale}px`,
      top:              `${this.offsetY() * scale}px`,
      'user-select':    'none',
      'pointer-events': 'none',
      'border-radius':  '0',
    };
  }

  // ── Save ─────────────────────────────────────────────────────────────────────

  async save(): Promise<void> {
    if (this.saving()) return;
    this.saving.set(true);
    try {
      await firstValueFrom(
        this.http.put(
          `${environment.identityUrl}/account/profile/avatar-position`,
          { offsetX: this.offsetX(), offsetY: this.offsetY(), zoom: this.zoom() },
        ),
      );
      this.positionSaved.emit({
        offsetX: this.offsetX(),
        offsetY: this.offsetY(),
        zoom:    this.zoom(),
      });
    } catch {
      this.toast.error('Грешка при запазване на позицията.');
    } finally {
      this.saving.set(false);
    }
  }

  // ── Helpers ──────────────────────────────────────────────────────────────────

  private get renderedW(): number {
    return (this.zoom() / 100) * 400;
  }

  private get renderedH(): number {
    if (!this.naturalW) return this.renderedW;
    return this.renderedW * this.naturalH / this.naturalW;
  }

  private clamp(): void {
    const rW = this.renderedW;
    const rH = this.renderedH;
    this.offsetX.update(v => Math.round(Math.min(0, Math.max(220 - rW, v))));
    this.offsetY.update(v => Math.round(Math.min(0, Math.max(220 - rH, v))));
  }
}
