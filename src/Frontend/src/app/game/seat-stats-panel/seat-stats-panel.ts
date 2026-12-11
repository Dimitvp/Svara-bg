import { Component, Input, OnInit, signal } from '@angular/core';
import { DecimalPipe } from '@angular/common';

export interface SeatStatsPanelData {
  position:       number;
  playerId:       string;
  x:              number;
  y:              number;
  side:           'left' | 'right';
  /** A badge on the avatar's lower or upper corner (on the side given by `side`), or beside it. */
  corner:         'lower' | 'upper' | null;
  chips:          number;
  chipsWagered:   number;
  isBlind:        boolean;
  blindBetAmount: number;
  defaultOpen:    boolean;
}

@Component({
  selector:    'app-seat-stats-panel',
  standalone:  true,
  imports:     [DecimalPipe],
  templateUrl: './seat-stats-panel.html',
  styleUrl:    './seat-stats-panel.scss',
})
export class SeatStatsPanelComponent implements OnInit {
  @Input({ required: true }) data!: SeatStatsPanelData;

  readonly collapsed = signal(true);

  // Seeded once, in ngOnInit (see the `track m.playerId` in game-table.html) — must NOT
  // re-run on later @Input updates, otherwise a manually toggled panel would snap back
  // open/closed whenever isCurrentActor/dealerPosition shift to this seat.
  ngOnInit(): void {
    this.collapsed.set(!this.data.defaultOpen);
  }
}
