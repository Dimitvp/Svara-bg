import { ComponentFixture, TestBed } from '@angular/core/testing';
import { BotTableSetting } from '../shared/models/bot.models';
import { Bots } from './bots';
import { BotsService } from './bots.service';

class FakeBotsService {
  tables: BotTableSetting[] = [];
  limits: { tableName: string; maxBots: number }[] = [];

  list = async () => this.tables.map((t) => ({ ...t }));
  setLimit = async (tableName: string, maxBots: number) => {
    this.limits.push({ tableName, maxBots });
    const table = this.tables.find((t) => t.tableName === tableName)!;
    table.maxBots = maxBots;
  };
}

function table(tableName: string, maxBots: number, reportedMsAgo = 2_000): BotTableSetting {
  return {
    tableName, capacity: 3, maxBots, humansSeated: 1, botsSeated: 2,
    lastReportAt: new Date(Date.now() - reportedMsAgo).toISOString(), limitChangedAt: null,
  };
}

describe('Bots', () => {
  let fixture: ComponentFixture<Bots>;
  let service: FakeBotsService;

  beforeEach(async () => {
    service = new FakeBotsService();
    await TestBed.configureTestingModule({
      imports: [Bots],
      providers: [{ provide: BotsService, useValue: service }],
    }).compileComponents();
  });

  afterEach(() => fixture?.destroy());

  async function render(): Promise<HTMLElement> {
    fixture = TestBed.createComponent(Bots);
    fixture.detectChanges(); // ngOnInit starts the first load
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('lists every bot table with who sits there', async () => {
    service.tables = [table('Класика — 777 Цар', 3), table('Стандарт', 0)];

    const el = await render();

    const rows = el.querySelectorAll('tbody tr');
    expect(rows.length).toBe(2);
    expect(rows[0].textContent).toContain('Класика — 777 Цар');
    expect(rows[1].classList.contains('off')).toBe(true);
  });

  it('turns every table off with one click', async () => {
    service.tables = [table('Класика — 777 Цар', 3), table('Стандарт', 2)];
    await render();

    await fixture.componentInstance.setAll(false);

    expect(service.limits).toEqual([
      { tableName: 'Класика — 777 Цар', maxBots: 0 },
      { tableName: 'Стандарт', maxBots: 0 },
    ]);
  });

  it('warns when the bots have not reported for over a minute', async () => {
    service.tables = [table('Стандарт', 3, 5 * 60_000)];

    const el = await render();

    expect(el.textContent).toContain('Ботовете не са се обаждали');
  });
});
