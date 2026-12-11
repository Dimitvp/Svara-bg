import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../environments/environment';
import { BotTableSetting } from '../shared/models/bot.models';

@Injectable({ providedIn: 'root' })
export class BotsService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = environment.adminApiUrl;

  list(): Promise<BotTableSetting[]> {
    return firstValueFrom(this.http.get<BotTableSetting[]>(`${this.baseUrl}/bots`));
  }

  setLimit(tableName: string, maxBots: number): Promise<void> {
    return firstValueFrom(this.http.put<void>(`${this.baseUrl}/bots/limit`, { tableName, maxBots }));
  }
}
