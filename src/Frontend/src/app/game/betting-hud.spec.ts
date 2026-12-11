import { ComponentFixture, TestBed } from '@angular/core/testing';
import { BettingHudComponent } from './betting-hud';
import { LegalActionsDto, SeatDto, TableStateDto } from '../shared/models/game-state.model';

const ME = 'me';
const OTHER = 'other';

const NONE: LegalActionsDto = {
  canBlind: false, minBlind: 0, maxBlind: 0, canEndBlind: false,
  canFold: false, canCall: false, callAmount: 0,
  canRaise: false, minRaise: 0, maxRaise: 0, canDeclareLight: false,
};

function seat(playerId: string, position: number): SeatDto {
  return {
    playerId, displayName: playerId, position, chips: 490, chipsWagered: 10, status: 'Active',
    hasHand: true, revealedCards: null, isBlind: false, blindBetAmount: 0,
    disconnectGraceSecondsRemaining: null, isBot: false,
  };
}

function state(phase: string, actorId: string | null, options: LegalActionsDto | null): TableStateDto {
  return {
    tableId: 't', name: 'Маса', creatorId: ME, adminId: ME, phase, pot: 20, dealerPosition: 1,
    anteAmount: 10, threeSevensVariant: 'SevensBeat', twoSevensEnabled: true, maxBlindCircles: 2,
    maxPlayers: 9, maxBuyIn: null, hasPassword: false, isHouseTable: false,
    cardRevealPolicy: 'AutoReveal', seats: [seat(ME, 0), seat(OTHER, 1)], handsPlayed: 0,
    bannedPlayerIds: [], roundHistory: [], currentActorId: actorId, svarkaWinnerIds: null,
    allowKibik: true, observers: null, currentActorOptions: options,
  };
}

describe('BettingHudComponent', () => {
  let fixture: ComponentFixture<BettingHudComponent>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({ imports: [BettingHudComponent] }).compileComponents();
    fixture = TestBed.createComponent(BettingHudComponent);
    fixture.componentRef.setInput('myPlayerId', ME);
  });

  afterEach(() => fixture.destroy());

  function render(s: TableStateDto): string[] {
    fixture.componentRef.setInput('tableState', s);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    return Array.from(el.querySelectorAll('button')).map(b => b.textContent!.replace(/\s+/g, ' ').trim());
  }

  const has = (buttons: string[], text: string) => buttons.some(b => b.startsWith(text));

  it('offers the blind bet and its server minimum', () => {
    const buttons = render(state('BlindBet', ME, { ...NONE, canBlind: true, minBlind: 80, maxBlind: 490, canEndBlind: true }));

    expect(has(buttons, 'Залагам')).toBe(true);
    expect(has(buttons, 'Без сляпо')).toBe(true);
    expect(fixture.componentInstance.blindAmount).toBe(80);
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('мин. 80 ст.');
  });

  it('hides the blind bet when the stack is below the minimum', () => {
    const buttons = render(state('BlindBet', ME, { ...NONE, minBlind: 10, maxBlind: 5, canEndBlind: true }));

    expect(has(buttons, 'Залагам')).toBe(false);
    expect(has(buttons, 'Без сляпо')).toBe(true);
  });

  it('shows fold, call with the server amount and raise when all are legal', () => {
    const buttons = render(state('NormalBet', ME, {
      ...NONE, canFold: true, canCall: true, callAmount: 50, canRaise: true, minRaise: 50.01, maxRaise: 490,
    }));

    expect(has(buttons, 'Пас')).toBe(true);
    expect(buttons.find(b => b.startsWith('Плащам'))).toContain('50 ст.');
    expect(has(buttons, 'Вдигни')).toBe(true);
    expect(has(buttons, 'Светло')).toBe(false);
    expect(fixture.componentInstance.raiseAmount).toBe(100);
  });

  it('shows only fold and Светло when the stack cannot cover the call', () => {
    const buttons = render(state('NormalBet', ME, {
      ...NONE, canFold: true, callAmount: 50, minRaise: 50.01, maxRaise: 20, canDeclareLight: true,
    }));

    expect(has(buttons, 'Пас')).toBe(true);
    expect(has(buttons, 'Плащам')).toBe(false);
    expect(has(buttons, 'Вдигни')).toBe(false);
    expect(has(buttons, 'Светло')).toBe(true);
  });

  it('can call but not raise when the stack equals the call', () => {
    const buttons = render(state('NormalBet', ME, {
      ...NONE, canFold: true, canCall: true, callAmount: 50, minRaise: 50.01, maxRaise: 50,
    }));

    expect(has(buttons, 'Плащам')).toBe(true);
    expect(has(buttons, 'Вдигни')).toBe(false);
  });

  it('hides the call in LightBet when the server says it cannot be covered', () => {
    const buttons = render(state('LightBet', ME, { ...NONE, canFold: true, callAmount: 50 }));

    expect(has(buttons, 'Да — бия го!')).toBe(false);
    expect(has(buttons, 'Не — пасирам')).toBe(true);
  });

  it('keeps the amount the player set when the state updates during the same turn', () => {
    const raising = { ...NONE, canFold: true, canCall: true, callAmount: 50, canRaise: true, minRaise: 50.01, maxRaise: 490 };
    render(state('NormalBet', ME, raising));
    fixture.componentInstance.raiseAmount = 300;

    render({ ...state('NormalBet', ME, raising), pot: 70 });
    fixture.componentRef.setInput('isActing', true);
    fixture.detectChanges();

    expect(fixture.componentInstance.raiseAmount).toBe(300);
  });

  it('pulls the amount back inside the range when the server narrows it mid-turn', () => {
    render(state('NormalBet', ME, { ...NONE, canFold: true, canRaise: true, minRaise: 20, maxRaise: 490 }));
    fixture.componentInstance.raiseAmount = 400;

    render(state('NormalBet', ME, { ...NONE, canFold: true, canRaise: true, minRaise: 20, maxRaise: 250 }));

    expect(fixture.componentInstance.raiseAmount).toBe(250);
  });

  it('suggests a fresh amount for the next decision', () => {
    render(state('BlindBet', ME, { ...NONE, canBlind: true, minBlind: 20, maxBlind: 490, canEndBlind: true }));
    fixture.componentInstance.blindAmount = 200;

    render(state('BlindBet', OTHER, NONE));
    render(state('BlindBet', ME, { ...NONE, canBlind: true, minBlind: 40, maxBlind: 490, canEndBlind: true }));

    expect(fixture.componentInstance.blindAmount).toBe(40);
  });

  it('shows no actions while another player is to act', () => {
    const buttons = render(state('NormalBet', OTHER, { ...NONE, canFold: true, canCall: true }));

    expect(buttons).toEqual([]);
    expect(fixture.componentInstance.isMyTurn).toBe(false);
  });
});
