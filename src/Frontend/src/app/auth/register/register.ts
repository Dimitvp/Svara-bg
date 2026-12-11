import { Component, inject, signal, viewChild } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { RouterLink } from '@angular/router';
import { ReactiveFormsModule, FormBuilder, Validators } from '@angular/forms';
import { AuthService } from '../auth.service';
import { ToastService } from '../../shared/services/toast.service';
import { friendlyHttpError } from '../../shared/utils/error.util';
import { environment } from '../../../environments/environment';
import { RegistrationGuardComponent } from '../../shared/components/registration-guard/registration-guard';
import { EmailTypoHintComponent } from '../../shared/components/email-typo-hint/email-typo-hint';
import { hasUppercase, hasDigit, hasSpecial, passwordStrength, passwordsMatch } from '../../shared/validators/password.validators';

@Component({
  selector: 'app-register',
  imports: [RouterLink, ReactiveFormsModule, RegistrationGuardComponent, EmailTypoHintComponent],
  templateUrl: './register.html',
  styleUrl: './register.scss',
})
export class RegisterComponent {
  private readonly fb    = inject(FormBuilder);
  private readonly http  = inject(HttpClient);
  private readonly toast = inject(ToastService);
  readonly auth          = inject(AuthService);
  readonly guard         = viewChild.required(RegistrationGuardComponent);

  readonly form = this.fb.group({
    email:           ['', [Validators.required, Validators.email]],
    displayName:     ['', [Validators.required, Validators.minLength(3), Validators.maxLength(32)]],
    password:        ['', [Validators.required, Validators.minLength(10), passwordStrength]],
    confirmPassword: ['', Validators.required],
  }, { validators: passwordsMatch });

  submitting          = signal(false);
  showPassword        = signal(false);
  showConfirmPassword = signal(false);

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

  onSubmit(): void {
    if (this.form.invalid || this.submitting() || !this.guard().ready()) return;
    this.submitting.set(true);

    // No avatar in the request — the backend auto-assigns a default (deterministic per user)
    // when none is given. Customizing it happens later from the profile page, once logged in;
    // that page already has the full upload/positioning UI.
    const { email, displayName, password } = this.form.getRawValue();

    this.http.post(`${environment.identityUrl}/users/register`,
      { email, displayName, password, ...this.guard().proof() })
      .subscribe({
        next: () => this.auth.startLogin(),
        error: err => {
          this.submitting.set(false);
          this.guard().reset();
          this.toast.error(friendlyHttpError(err, 'Регистрацията не успя. Провери данните и опитай отново.'));
        },
      });
  }

  fieldError(name: string): string | null {
    const c = this.form.get(name);
    if (!c || !c.dirty || !c.invalid) return null;
    if (c.hasError('required'))   return 'Полето е задължително.';
    if (c.hasError('email'))      return 'Невалиден имейл адрес.';
    if (c.hasError('minlength'))  return `Минимум ${c.errors?.['minlength'].requiredLength} символа.`;
    if (c.hasError('maxlength'))  return `Максимум ${c.errors?.['maxlength'].requiredLength} символа.`;
    return null;
  }
}
