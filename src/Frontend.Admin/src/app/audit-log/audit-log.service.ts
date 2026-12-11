import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../environments/environment';
import { AuditLogEntryDto } from '../shared/models/audit-log.models';

@Injectable({ providedIn: 'root' })
export class AuditLogService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = environment.adminApiUrl;

  list(page: number, size: number): Promise<AuditLogEntryDto[]> {
    return firstValueFrom(
      this.http.get<AuditLogEntryDto[]>(`${this.baseUrl}/audit-log?page=${page}&size=${size}`),
    );
  }
}
