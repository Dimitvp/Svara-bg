import { CardDto } from '../shared/models/game-state.model';

const RANK_LABELS: Record<string, string> = {
  Ace: 'A', King: 'K', Queen: 'Q', Jack: 'J',
  Ten: '10', Nine: '9', Eight: '8', Seven: '7',
};

const SUIT_SYMBOLS: Record<string, string> = {
  Clubs: '♣', Diamonds: '♦', Hearts: '♥', Spades: '♠',
};

export function rankLabel(rank: string): string { return RANK_LABELS[rank] ?? rank; }
export function suitSymbol(suit: string): string { return SUIT_SYMBOLS[suit] ?? suit; }
export function isRedSuit(suit: string): boolean { return suit === 'Hearts' || suit === 'Diamonds'; }
export function isChechak(card: CardDto): boolean { return card.rank === 'Seven' && card.suit === 'Clubs'; }
