import { phaseLabel, tableActivity } from './table-activity.util';

describe('tableActivity', () => {
  it('is empty when nobody is seated, whatever the phase', () => {
    expect(tableActivity({ seatsOccupied: 0, phase: 'Waiting' })).toBe('empty');
    expect(tableActivity({ seatsOccupied: 0, phase: 'Complete' })).toBe('empty');
  });

  it('is occupied when players sit between hands', () => {
    expect(tableActivity({ seatsOccupied: 1, phase: 'Waiting' })).toBe('occupied');
    expect(tableActivity({ seatsOccupied: 3, phase: 'Complete' })).toBe('occupied');
  });

  it.each(['Ante', 'Dealing', 'BlindBet', 'NormalBet', 'LightBet', 'Showdown', 'Svarka'])(
    'is playing during %s',
    phase => expect(tableActivity({ seatsOccupied: 2, phase })).toBe('playing'),
  );
});

describe('phaseLabel', () => {
  it('labels every phase Game sends', () => {
    expect(phaseLabel('BlindBet')).toBe('Сляпо залагане');
    expect(phaseLabel('NormalBet')).toBe('Залагане');
    expect(phaseLabel('LightBet')).toBe('Светло');
  });

  it('falls back to the raw value for an unknown phase', () => {
    expect(phaseLabel('Something')).toBe('Something');
  });
});
