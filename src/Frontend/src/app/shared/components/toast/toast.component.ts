import { Component, inject } from '@angular/core';
import { ToastService } from '../../services/toast.service';

@Component({
  selector: 'app-toast',
  template: `
    <div class="toast-stack">
      @for (t of toast.toasts(); track t.id) {
        <div
          class="toast toast--{{ t.type }}"
          role="alert"
          aria-live="assertive"
          aria-atomic="true"
        >
          <span class="toast__msg">{{ t.message }}</span>
          @if (t.action) {
            <button class="toast__action" (click)="t.action.onClick(); toast.dismiss(t.id)">
              {{ t.action.label }}
            </button>
          }
          <button class="toast__close" (click)="toast.dismiss(t.id)" aria-label="Затвори">✕</button>
        </div>
      }
    </div>
  `,
  styles: [`
    .toast-stack {
      position: fixed;
      bottom: 1.5rem;
      left: 50%;
      transform: translateX(-50%);
      display: flex;
      flex-direction: column;
      gap: 8px;
      align-items: center;
      z-index: 9999;
      pointer-events: none;
    }

    .toast {
      display: flex;
      align-items: center;
      gap: 0.75rem;
      padding: 0.7rem 1.1rem 0.7rem 1.25rem;
      border-radius: 10px;
      font-family: var(--font-body, sans-serif);
      font-size: 0.925rem;
      width: min(480px, 92vw);
      box-shadow: 0 4px 20px rgba(0,0,0,0.4);
      animation: toast-in 0.2s ease;
      pointer-events: auto;

      &--error   { background: #6b1e1e; color: #ffd7d7; border: 1px solid #9e3333; }
      &--success { background: #1a4a1a; color: #b8f0b8; border: 1px solid #2d7a2d; }
      &--info    { background: #1e3a5f; color: #b8d8f8; border: 1px solid #2d5e9e; }
    }

    .toast__msg { flex: 1; line-height: 1.4; }

    .toast__action {
      background: transparent;
      border: 1px solid rgba(255,255,255,0.4);
      color: #fff;
      padding: 4px 10px;
      border-radius: 6px;
      cursor: pointer;
      font-size: 12px;
      margin-left: 8px;
      white-space: nowrap;
      flex-shrink: 0;
      &:hover { border-color: white; background: rgba(255,255,255,0.1); }
    }

    .toast__close {
      background: none;
      border: none;
      cursor: pointer;
      color: inherit;
      opacity: 0.7;
      font-size: 0.8rem;
      padding: 0.1rem 0.25rem;
      border-radius: 4px;
      flex-shrink: 0;
      &:hover { opacity: 1; }
    }

    @keyframes toast-in {
      from { opacity: 0; transform: translateY(10px); }
      to   { opacity: 1; transform: translateY(0); }
    }
  `],
})
export class ToastComponent {
  readonly toast = inject(ToastService);
}
