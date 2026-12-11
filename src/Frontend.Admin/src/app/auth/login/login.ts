import { Component, ElementRef, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import * as QRCode from 'qrcode';
import { AuthService } from '../auth.service';
import { extractErrorMessage } from '../../shared/utils/error-message';
import { PendingTotpResetResponse } from '../../shared/models/auth.models';

type Step = 'credentials' | 'enroll' | 'verify';

@Component({
  selector: 'app-login',
  imports: [FormsModule],
  templateUrl: './login.html',
  styleUrl: './login.scss',
})
export class Login {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  readonly qrCanvas = viewChild<ElementRef<HTMLCanvasElement>>('qrCanvas');

  readonly step = signal<Step>('credentials');
  readonly email = signal('');
  readonly password = signal('');
  readonly code = signal('');
  readonly manualEntrySecret = signal('');
  readonly backupCodes = signal<string[] | null>(null);
  readonly error = signal<string | null>(null);
  readonly busy = signal(false);

  /** True once the operator clicks "изгубих телефона си" on the verify screen. */
  readonly useBackupCode = signal(false);
  readonly backupCode = signal('');

  /** A teammate's pending request to reset this account's 2FA, if one exists. */
  readonly pendingReset = signal<PendingTotpResetResponse | null>(null);

  async submitCredentials(): Promise<void> {
    this.error.set(null);
    this.busy.set(true);
    try {
      const response = await this.auth.login(this.email(), this.password());
      if (response.requiresEnrollment) {
        await this.startEnrollment();
      } else {
        this.step.set('verify');
        await this.checkPendingReset();
      }
    } catch (err) {
      this.error.set(extractErrorMessage(err, 'Неуспешен вход.'));
    } finally {
      this.busy.set(false);
    }
  }

  private async checkPendingReset(): Promise<void> {
    try {
      const result = await this.auth.getPendingTotpReset();
      this.pendingReset.set(result.requestId ? result : null);
    } catch {
      // Non-critical: the normal TOTP/backup-code paths still work if this check fails.
      this.pendingReset.set(null);
    }
  }

  /** A teammate approved (created) a reset request; this account's own pending token approves it,
   *  which clears 2FA server-side, then re-enrollment starts immediately with the same token. */
  async approveReset(): Promise<void> {
    const requestId = this.pendingReset()?.requestId;
    if (!requestId) return;

    this.error.set(null);
    this.busy.set(true);
    try {
      await this.auth.approveTotpReset(requestId);
      this.pendingReset.set(null);
      this.useBackupCode.set(false);
      await this.startEnrollment();
    } catch (err) {
      this.error.set(extractErrorMessage(err, 'Неуспешно потвърждение на ресета.'));
    } finally {
      this.busy.set(false);
    }
  }

  async verifyBackupCode(): Promise<void> {
    this.error.set(null);
    this.busy.set(true);
    try {
      await this.auth.verifyBackupCode(this.backupCode());
      await this.router.navigateByUrl('/players');
    } catch (err) {
      this.error.set(extractErrorMessage(err, 'Невалиден резервен код.'));
    } finally {
      this.busy.set(false);
    }
  }

  private async startEnrollment(): Promise<void> {
    const enrollment = await this.auth.beginEnrollment();
    this.manualEntrySecret.set(enrollment.manualEntrySecret);
    this.step.set('enroll');

    // Wait a tick for the canvas to exist in the DOM before drawing into it.
    setTimeout(() => {
      const canvas = this.qrCanvas()?.nativeElement;
      if (canvas) void QRCode.toCanvas(canvas, enrollment.otpAuthUri, { width: 220 });
    });
  }

  async confirmEnrollment(): Promise<void> {
    this.error.set(null);
    this.busy.set(true);
    try {
      const result = await this.auth.confirmEnrollment(this.code());
      this.backupCodes.set(result.backupCodes);
    } catch (err) {
      this.error.set(extractErrorMessage(err, 'Невалиден код.'));
    } finally {
      this.busy.set(false);
    }
  }

  async verify(): Promise<void> {
    this.error.set(null);
    this.busy.set(true);
    try {
      await this.auth.verifyTotp(this.code());
      await this.router.navigateByUrl('/players');
    } catch (err) {
      this.error.set(extractErrorMessage(err, 'Невалиден код.'));
    } finally {
      this.busy.set(false);
    }
  }

  async continueAfterBackupCodes(): Promise<void> {
    await this.router.navigateByUrl('/players');
  }
}
