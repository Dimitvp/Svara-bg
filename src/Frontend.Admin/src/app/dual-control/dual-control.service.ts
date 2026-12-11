import { HttpClient, HttpContext } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../environments/environment';
import { DualControlRequestDto, SensitiveActionType } from '../shared/models/dual-control.models';
import { WITH_STEP_UP } from '../auth/step-up.context';

@Injectable({ providedIn: 'root' })
export class DualControlService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = environment.adminApiUrl;

  listPending(): Promise<DualControlRequestDto[]> {
    return firstValueFrom(this.http.get<DualControlRequestDto[]>(`${this.baseUrl}/dual-control/requests/pending`));
  }

  create(actionType: SensitiveActionType, payloadJson: string, reason: string): Promise<DualControlRequestDto> {
    return firstValueFrom(
      this.http.post<DualControlRequestDto>(`${this.baseUrl}/dual-control/requests`, {
        actionType,
        payloadJson,
        reason,
      }),
    );
  }

  /** Requires a step-up token (see AuthService.reauth) to already be held — the interceptor
   *  attaches it as X-Step-Up-Token only when this HttpContext flag is set. */
  approve(id: string): Promise<DualControlRequestDto> {
    return firstValueFrom(
      this.http.post<DualControlRequestDto>(
        `${this.baseUrl}/dual-control/requests/${id}/approve`,
        null,
        { context: new HttpContext().set(WITH_STEP_UP, true) },
      ),
    );
  }

  reject(id: string, note: string): Promise<DualControlRequestDto> {
    return firstValueFrom(
      this.http.post<DualControlRequestDto>(`${this.baseUrl}/dual-control/requests/${id}/reject`, { note }),
    );
  }
}
