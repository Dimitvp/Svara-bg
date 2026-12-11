import { AbstractControl, ValidationErrors } from '@angular/forms';

export function hasUppercase(v: string): boolean { return /[A-Z]/.test(v); }
export function hasDigit(v: string): boolean     { return /[0-9]/.test(v); }
export function hasSpecial(v: string): boolean   { return /[^a-zA-Z0-9]/.test(v); }

// Mirrors Identity's password policy (Program.cs: RequireDigit, RequiredLength=10,
// RequireUppercase, RequireNonAlphanumeric) so the form fails the same way the
// backend would, before ever submitting.
export function passwordStrength(ctrl: AbstractControl): ValidationErrors | null {
  const v = ctrl.value as string ?? '';
  const errors: ValidationErrors = {};
  if (!hasUppercase(v)) errors['requireUppercase']       = true;
  if (!hasDigit(v))     errors['requireDigit']           = true;
  if (!hasSpecial(v))   errors['requireNonAlphanumeric'] = true;
  return Object.keys(errors).length ? errors : null;
}

export function passwordsMatch(group: AbstractControl): ValidationErrors | null {
  const pw  = group.get('password')?.value;
  const cpw = group.get('confirmPassword')?.value;
  return pw === cpw ? null : { passwordsMismatch: true };
}
