import { TestBed } from '@angular/core/testing';
import { ShownHand, ShownHandsComponent } from './shown-hands';

describe('ShownHandsComponent', () => {
  function render(hands: ShownHand[]): HTMLElement {
    const fixture = TestBed.createComponent(ShownHandsComponent);
    fixture.componentRef.setInput('hands', hands);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  const stamat: ShownHand = {
    playerId: 's', name: 'Stamat', score: 30, best: true,
    cards: [{ rank: 'Queen', suit: 'Clubs' }, { rank: 'Queen', suit: 'Hearts' }, { rank: 'Seven', suit: 'Clubs' }],
  };
  const ginka: ShownHand = {
    playerId: 'g', name: 'Ginka', score: 9, best: false,
    cards: [{ rank: 'Nine', suit: 'Spades' }, { rank: 'Eight', suit: 'Diamonds' }, { rank: 'Seven', suit: 'Hearts' }],
  };

  it('spells out each hand: name, cards and score, in the given order', () => {
    const rows = Array.from(render([stamat, ginka]).querySelectorAll('.sh__row'));
    const parts = rows.map(r => ['.sh__name', '.sh__cards', '.sh__score']
      .map(part => r.querySelector(part)!.textContent!.replace(/\s+/g, '')));
    expect(parts).toEqual([['Stamat', 'Q♣Q♥7♣', '30т.'], ['Ginka', '9♠8♦7♥', '9т.']]);
  });

  it('marks red suits, the Chechak and the best hand', () => {
    const el = render([stamat, ginka]);
    const cards = Array.from(el.querySelectorAll('.sh__row')[0].querySelectorAll('.sh__card'));
    expect(cards.map(c => c.classList.contains('sh__card--red'))).toEqual([false, true, false]);
    expect(cards[2].classList.contains('sh__card--chechak')).toBe(true);
    expect(el.querySelectorAll('.sh__row--best').length).toBe(1);
  });
});
