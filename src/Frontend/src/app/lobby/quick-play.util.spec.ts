import { TableSummary } from '../shared/models/table.model';
import { pickQuickPlayTable, quickPlayBuyIn } from './quick-play.util';

const table = (overrides: Partial<TableSummary>): TableSummary => ({
  tableId: 't', name: '', creatorId: '', creatorName: '', adminId: '', adminName: '',
  seatsOccupied: 3, seatsTotal: 9, botsSeated: 3, anteAmount: 10, maxBuyIn: null,
  hasPassword: false, isHouseTable: true, threeSevensVariant: 'SevensBeat', twoSevensEnabled: false,
  phase: 'NormalBet', allowKibik: true, players: [],
  ...overrides,
});

describe('pickQuickPlayTable', () => {
  const pickId = (tables: TableSummary[], balance = 1000) => pickQuickPlayTable(tables, balance)?.tableId ?? null;

  it('prefers a hand in play, then more people', () => {
    expect(pickId([
      table({ tableId: 'waiting', phase: 'Waiting', botsSeated: 0 }),
      table({ tableId: 'bots' }),
      table({ tableId: 'people', botsSeated: 1 }),
    ])).toBe('people');
  });

  it.each([
    ['empty',            { seatsOccupied: 0, botsSeated: 0 }],
    ['full',             { seatsOccupied: 9 }],
    ['locked',           { hasPassword: true }],
    ['made by a player', { isHouseTable: false }],
    ['too expensive',    { anteAmount: 5000 }],
  ])('skips a table that is %s', (_, overrides) => {
    expect(pickId([table(overrides)])).toBeNull();
  });

  it('finds nothing for a player without chips', () => {
    expect(pickId([table({})], 0)).toBeNull();
  });
});

describe('quickPlayBuyIn', () => {
  it.each([
    [{ anteAmount: 5,  maxBuyIn: null }, 1000, 100],
    [{ anteAmount: 50, maxBuyIn: null }, 1000, 500],
    [{ anteAmount: 50, maxBuyIn: 300 },  1000, 300],
    [{ anteAmount: 10, maxBuyIn: null }, 40,   40],
  ])('for %o with a balance of %i is %i', (rules, balance, expected) => {
    expect(quickPlayBuyIn(rules, balance)).toBe(expected);
  });
});
