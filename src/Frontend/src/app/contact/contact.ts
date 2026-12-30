import { Component, inject, signal, viewChild, OnInit } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Meta, Title } from '@angular/platform-browser';
import { ReactiveFormsModule, FormBuilder, Validators } from '@angular/forms';
import { NavbarComponent } from '../shared/components/navbar/navbar';
import { FooterComponent } from '../shared/components/footer/footer';
import { RegistrationGuardComponent } from '../shared/components/registration-guard/registration-guard';
import { ToastService } from '../shared/services/toast.service';
import { friendlyHttpError } from '../shared/utils/error.util';
import { environment } from '../../environments/environment';

@Component({
  selector: 'app-contact',
  imports: [ReactiveFormsModule, NavbarComponent, FooterComponent, RegistrationGuardComponent],
  templateUrl: './contact.html',
  styleUrl: './contact.scss',
})
export class ContactComponent implements OnInit {
  private readonly fb    = inject(FormBuilder);
  private readonly http  = inject(HttpClient);
  private readonly toast = inject(ToastService);
  private readonly title = inject(Title);
  private readonly meta  = inject(Meta);
  readonly guard         = viewChild(RegistrationGuardComponent);

  ngOnInit(): void {
    this.title.setTitle('Контакти | Свара.bg');
    this.meta.updateTag({
      name: 'description',
      content: 'Пиши ни за въпроси, проблеми или предложения за Свара.bg — безплатната българска игра на карти онлайн.',
    });
  }

  readonly form = this.fb.group({
    name:     ['', [Validators.required, Validators.maxLength(100)]],
    email:    ['', [Validators.required, Validators.email]],
    message:  ['', [Validators.required, Validators.maxLength(4000)]],
  });

  submitting = signal(false);
  submitted  = signal(false);

  onSubmit(): void {
    const guard = this.guard();
    if (this.form.invalid || this.submitting() || !guard?.ready()) return;
    this.submitting.set(true);

    const { turnstileToken, website: honeypot } = guard.proof();
    this.http.post(`${environment.identityUrl}/users/contact`, { ...this.form.getRawValue(), turnstileToken, honeypot })
      .subscribe({
        next: () => {
          this.submitting.set(false);
          this.submitted.set(true);
        },
        error: err => {
          this.submitting.set(false);
          guard.reset();
          this.toast.error(friendlyHttpError(err, 'Съобщението не бе изпратено. Опитай отново.'));
        },
      });
  }

  fieldError(name: string): string | null {
    const c = this.form.get(name);
    if (!c || !c.dirty || !c.invalid) return null;
    if (c.hasError('required'))  return 'Полето е задължително.';
    if (c.hasError('email'))     return 'Невалиден имейл адрес.';
    if (c.hasError('maxlength')) return `Максимум ${c.errors?.['maxlength'].requiredLength} символа.`;
    return null;
  }
}
