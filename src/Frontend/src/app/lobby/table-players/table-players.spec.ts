import { ComponentFixture, TestBed } from '@angular/core/testing';
import { TablePlayersComponent } from './table-players';
import { TableSummaryPlayer } from '../../shared/models/table.model';

const player = (overrides: Partial<TableSummaryPlayer> = {}): TableSummaryPlayer => ({
  playerId: 'p1', displayName: 'Иван', isBot: false, chips: 500,
  avatarUrl: null, avatarOffsetX: null, avatarOffsetY: null, avatarZoom: null,
  ...overrides,
});

describe('TablePlayersComponent', () => {
  let fixture: ComponentFixture<TablePlayersComponent>;

  const render = (players: TableSummaryPlayer[], myId: string | null = null): HTMLElement => {
    fixture = TestBed.createComponent(TablePlayersComponent);
    fixture.componentRef.setInput('players', players);
    fixture.componentRef.setInput('myId', myId);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  };

  it('lists every player with their name and chips', () => {
    const el = render([player(), player({ playerId: 'p2', displayName: 'Гошо', chips: 1250 })]);

    const rows = [...el.querySelectorAll('.tp__player')].map(r => r.textContent);
    expect(rows).toHaveLength(2);
    expect(rows[0]).toContain('Иван');
    expect(rows[0]).toContain('500 ст.');
    expect(rows[1]).toContain('Гошо');
    expect(rows[1]).toContain('1,250 ст.');
  });

  it('shows the avatar when there is one and initials otherwise', () => {
    const el = render([player({ avatarUrl: '/avatars/a.png' }), player({ playerId: 'p2', displayName: 'гошо' })]);

    const avatars = el.querySelectorAll('.tp__avatar');
    expect(avatars[0].querySelector('img')?.getAttribute('src')).toBe('/avatars/a.png');
    expect(avatars[1].querySelector('img')).toBeNull();
    expect(avatars[1].textContent?.trim()).toBe('ГО');
  });

  it('falls back to initials when the avatar does not load', () => {
    const el = render([player({ avatarUrl: '/avatars/gone.png' })]);

    el.querySelector('img')!.dispatchEvent(new Event('error'));
    fixture.detectChanges();

    expect(el.querySelector('img')).toBeNull();
    expect(el.querySelector('.tp__avatar')?.textContent?.trim()).toBe('ИВ');
  });

  it('marks bots and me', () => {
    const el = render([player(), player({ playerId: 'p2', isBot: true })], 'p1');

    const rows = el.querySelectorAll('.tp__player');
    expect(rows[0].classList).toContain('tp__player--me');
    expect(rows[0].querySelector('.tp__bot')).toBeNull();
    expect(rows[1].querySelector('.tp__bot')).not.toBeNull();
  });
});
