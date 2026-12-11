import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../environments/environment';
import { PagedResult, PlayerDetail, PlayerEntry } from '../shared/models/player.models';
import { DualControlRequestDto } from '../shared/models/dual-control.models';

@Injectable({ providedIn: 'root' })
export class PlayersService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = environment.adminApiUrl;

  list(page: number, size: number, search: string): Promise<PagedResult<PlayerEntry>> {
    let url = `${this.baseUrl}/players?page=${page}&size=${size}`;
    if (search.trim()) url += `&search=${encodeURIComponent(search.trim())}`;
    return firstValueFrom(this.http.get<PagedResult<PlayerEntry>>(url));
  }

  get(id: string): Promise<PlayerDetail> {
    return firstValueFrom(this.http.get<PlayerDetail>(`${this.baseUrl}/players/${id}`));
  }

  /** Always creates a dual-control request — ban never executes directly, see CLAUDE.md policy. */
  requestBan(id: string, durationDays: number | null, reason: string): Promise<DualControlRequestDto> {
    return firstValueFrom(
      this.http.post<DualControlRequestDto>(`${this.baseUrl}/players/${id}/ban`, { durationDays, reason }),
    );
  }

  requestUnban(id: string, reason: string): Promise<DualControlRequestDto> {
    return firstValueFrom(
      this.http.post<DualControlRequestDto>(`${this.baseUrl}/players/${id}/unban`, { reason }),
    );
  }

  /**
   * Below the 50,000-chip threshold this executes immediately (returns void); above it, the
   * backend creates a dual-control request instead and returns it — the caller distinguishes by
   * response shape (204 No Content vs 200 with a body).
   */
  async adjustChips(
    id: string,
    delta: number,
    reason: string,
  ): Promise<DualControlRequestDto | null> {
    const response = await firstValueFrom(
      this.http.patch(`${this.baseUrl}/players/${id}/chips`, { delta, reason }, { observe: 'response' }),
    );
    return response.status === 200 ? (response.body as DualControlRequestDto) : null;
  }
}
