import { Component, input } from '@angular/core';
import { CardDto } from '../../shared/models/game-state.model';
import { isChechak, isRedSuit, rankLabel, suitSymbol } from '../card-labels';

export interface ShownHand {
  readonly playerId: string;
  readonly name:     string;
  readonly cards:    readonly CardDto[];
  readonly score:    number | null;
  /** The highest score among the shown hands (ties included). */
  readonly best:     boolean;
}

/**
 * The other players' shown hands as text, one row each: name, cards, score. On a portrait phone
 * the cards on the table are too small to read; this sits in the action area, which has room once
 * the hand is over.
 */
@Component({
  selector: 'app-shown-hands',
  templateUrl: './shown-hands.html',
  styleUrl: './shown-hands.scss',
})
export class ShownHandsComponent {
  readonly hands = input.required<readonly ShownHand[]>();

  readonly rankLabel  = rankLabel;
  readonly suitSymbol = suitSymbol;
  readonly isRed      = isRedSuit;
  readonly isChechak  = isChechak;
}
