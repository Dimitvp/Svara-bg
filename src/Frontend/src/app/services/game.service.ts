import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { DiscoverTableEntry } from '../shared/models/table.model';

@Injectable({ providedIn: 'root' })
export class GameService {
  private readonly http = inject(HttpClient);

  discoverTables(excludeTableId: string): Observable<DiscoverTableEntry[]> {
    return this.http.get<DiscoverTableEntry[]>(
      `${environment.gameApiUrl}/tables/discover?excludeTableId=${excludeTableId}`
    );
  }
}
