import { Injectable, signal } from '@angular/core';

export type ToastType = 'error' | 'success' | 'info';

export interface ToastAction {
  label: string;
  onClick: () => void;
}

export interface Toast {
  id:       string;
  message:  string;
  type:     ToastType;
  duration: number;
  action?:  ToastAction;
}

export interface ToastOptions {
  action?:   ToastAction;
  duration?: number;
}

@Injectable({ providedIn: 'root' })
export class ToastService {
  readonly toasts = signal<Toast[]>([]);

  show(message: string, type: ToastType = 'info', duration = 5000, action?: ToastAction): void {
    const toast: Toast = { id: crypto.randomUUID(), message, type, duration, action };
    this.toasts.update(list => [...list, toast]);
    window.setTimeout(() => this.dismiss(toast.id), toast.duration);
  }

  dismiss(id: string): void {
    this.toasts.update(list => list.filter(t => t.id !== id));
  }

  error(message: string, options?: ToastOptions):   void { this.show(message, 'error',   options?.duration ?? 5000, options?.action); }
  success(message: string, options?: ToastOptions): void { this.show(message, 'success', options?.duration ?? 5000, options?.action); }
  info(message: string, options?: ToastOptions):    void { this.show(message, 'info',    options?.duration ?? 5000, options?.action); }
}
