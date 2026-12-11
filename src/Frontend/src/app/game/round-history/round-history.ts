import { Component, Input, HostListener, OnInit, signal } from '@angular/core';
import { DecimalPipe } from '@angular/common';

export interface RoundHistoryEntry {
  roundIndex:  number;
  winnerName:  string;
  combination: string;
  score:       number;
  pot:         number;
}

export function comboLabel(raw: string | undefined): string {
  const map: Record<string, string> = {
    ThreeSevens:  'Три 7',
    ThreeAces:    'Три А',
    ThreeOfAKind: 'Три еднакви',
    TwoAces:      'Два А',
    TwoSevens:    'Два 7',
    Flush:        'Флуш',
    HighCard:     'Висока карта',
  };
  return raw ? (map[raw] ?? raw) : '—';
}

@Component({
  selector:    'app-round-history',
  standalone:  true,
  imports:     [DecimalPipe],
  templateUrl: './round-history.html',
  styleUrl:    './round-history.scss',
})
export class RoundHistoryComponent implements OnInit {
  @Input() entries: RoundHistoryEntry[] = [];
  /** Laid out where it is placed (e.g. in the phone menu), always open, instead of floating at the side. */
  @Input() inline = false;

  readonly collapsed = signal(false);

  ngOnInit(): void {
    this.collapsed.set(!this.inline && window.innerWidth < 900);
  }

  @HostListener('window:resize')
  onResize(): void {
    this.collapsed.set(!this.inline && window.innerWidth < 900);
  }
}
