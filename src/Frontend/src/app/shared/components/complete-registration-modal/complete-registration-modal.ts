import { Component, EventEmitter, Input, Output, inject, signal, viewChild } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { AuthService } from '../../../auth/auth.service';
import { ToastService } from '../../services/toast.service';
import { friendlyHttpError } from '../../utils/error.util';
import { environment } from '../../../../environments/environment';
import { RegistrationGuardComponent } from '../registration-guard/registration-guard';
import { EmailTypoHintComponent } from '../email-typo-hint/email-typo-hint';
import { hasUppercase, hasDigit, hasSpecial, passwordStrength, passwordsMatch } from '../../validators/password.validators';

@Component({
  selector: 'app-complete-registration-modal',
  standalone: true,
  imports: [ReactiveFormsModule, RegistrationGuardComponent, EmailTypoHintComponent],
  templateUrl: './complete-registration-modal.html',
  styleUrl: './complete-registration-modal.scss',
})
export class CompleteRegistrationModalComponent {
  private readonly fb    = inject(FormBuilder);
  private readonly http  = inject(HttpClient);
  private readonly toast = inject(ToastService);
  private readonly auth  = inject(AuthService);
  readonly guard         = viewChild.required(RegistrationGuardComponent);

  // 'zero-chips' frames the modal as blocking ("свърши ти балансът"); 'manual' is
  // the persistent navbar CTA ("запази прогреса"). Same form either way.
  @Input() reason: 'manual' | 'zero-chips' = 'manual';
  @Output() closed    = new EventEmitter<void>();
  @Output() upgraded  = new EventEmitter<void>();

  readonly submitting = signal(false);

  readonly form = this.fb.group({
    email:           ['', [Validators.required, Validators.email]],
    displayName:     ['', [Validators.required, Validators.minLength(3), Validators.maxLength(32)]],
    password:        ['', [Validators.required, Validators.minLength(10), passwordStrength]],
    confirmPassword: ['', Validators.required],
  }, { validators: passwordsMatch });

  private get pwValue(): string { return this.form.get('password')?.value ?? ''; }

  passwordRuleState(rule: 'length' | 'upper' | 'digit' | 'special'): 'ok' | 'fail' | 'neutral' {
    const dirty = !!this.form.get('password')?.dirty;
    const met = rule === 'length'  ? this.pwValue.length >= 10
              : rule === 'upper'   ? hasUppercase(this.pwValue)
              : rule === 'digit'   ? hasDigit(this.pwValue)
              :                      hasSpecial(this.pwValue);
    if (met)    return 'ok';
    if (dirty)  return 'fail';
    return 'neutral';
  }

  fieldError(name: string): string | null {
    const c = this.form.get(name);
    if (!c || !c.dirty || !c.invalid) return null;
    if (c.hasError('required'))  return 'Полето е задължително.';
    if (c.hasError('email'))     return 'Невалиден имейл адрес.';
    if (c.hasError('minlength')) return `Минимум ${c.errors?.['minlength'].requiredLength} символа.`;
    if (c.hasError('maxlength')) return `Максимум ${c.errors?.['maxlength'].requiredLength} символа.`;
    return null;
  }

  onSubmit(): void {
    if (this.form.invalid || this.submitting() || !this.guard().ready()) return;
    this.submitting.set(true);

    const { email, displayName, password } = this.form.getRawValue();

    this.http.post(`${environment.identityUrl}/users/upgrade`,
      { email, displayName, password, ...this.guard().proof() })
      .subscribe({
        next: async () => {
          await this.auth.refreshProfile();
          this.submitting.set(false);
          this.toast.success('Готово! Профилът ти вече е запазен.');
          this.upgraded.emit();
        },
        error: err => {
          this.submitting.set(false);
          this.guard().reset();
          this.toast.error(friendlyHttpError(err, 'Неуспешно запазване. Провери данните и опитай отново.'));
        },
      });
  }

  cancel(): void {
    if (this.submitting()) return;
    this.closed.emit();
  }

  onOverlayClick(event: MouseEvent): void {
    if ((event.target as HTMLElement).classList.contains('crm-overlay')) {
      this.cancel();
    }
  }
}
