import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AdminUserSummary } from '../models/auth.models';

@Injectable({ providedIn: 'root' })
export class AdminUsersService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = environment.adminApiUrl;

  list(): Promise<AdminUserSummary[]> {
    return firstValueFrom(this.http.get<AdminUserSummary[]>(`${this.baseUrl}/admin-users`));
  }
}
