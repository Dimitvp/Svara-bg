import { DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { AuditLogEntryDto } from '../shared/models/audit-log.models';
import { extractErrorMessage } from '../shared/utils/error-message';
import { AuditLogService } from './audit-log.service';

@Component({
  selector: 'app-audit-log',
  imports: [DatePipe],
  templateUrl: './audit-log.html',
  styleUrl: './audit-log.scss',
})
export class AuditLog implements OnInit {
  private readonly service = inject(AuditLogService);

  readonly entries = signal<AuditLogEntryDto[]>([]);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly page = signal(1);

  async ngOnInit(): Promise<void> {
    await this.load();
  }

  async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);
    try {
      this.entries.set(await this.service.list(this.page(), 50));
    } catch (err) {
      this.error.set(extractErrorMessage(err, 'Неуспешно зареждане на audit log-а.'));
    } finally {
      this.loading.set(false);
    }
  }

  async nextPage(): Promise<void> {
    this.page.update((p) => p + 1);
    await this.load();
  }

  async prevPage(): Promise<void> {
    if (this.page() <= 1) return;
    this.page.update((p) => p - 1);
    await this.load();
  }
}
