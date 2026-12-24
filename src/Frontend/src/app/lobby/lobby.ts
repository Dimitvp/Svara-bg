import { Component, OnInit, OnDestroy, inject, signal, computed } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Router, ActivatedRoute } from '@angular/router';
import { ReactiveFormsModule, FormsModule, FormBuilder, Validators, AbstractControl, ValidationErrors } from '@angular/forms';
import { interval, Subscription, Observable } from 'rxjs';
import { switchMap } from 'rxjs/operators';
import { AuthService } from '../auth/auth.service';
import { GameHubService } from '../services/game-hub.service';
import { ChatHubService } from '../services/chat-hub.service';
import { FriendsService } from '../services/friends.service';
import { KibikStateService } from '../services/kibik-state.service';
import { StreakService } from '../services/streak.service';
import { ToastService } from '../shared/services/toast.service';
import { NavbarComponent } from '../shared/components/navbar/navbar';
import { FooterComponent } from '../shared/components/footer/footer';
import { StreakBarComponent } from '../shared/components/streak-bar/streak-bar';
import { EntryModeModalComponent } from '../shared/components/entry-mode-modal/entry-mode-modal';
import { CompleteRegistrationModalComponent } from '../shared/components/complete-registration-modal/complete-registration-modal';
import { InstallAppBannerComponent } from '../shared/components/install-app-banner/install-app-banner';
import { SceneBackgroundComponent } from '../shared/components/scene-background/scene-background';
import { TableSummary, CreateTableRequest, ThreeSevensVariant, CardRevealPolicy, DiscoverTableEntry } from '../shared/models/table.model';
import { friendlyHubError } from '../shared/utils/error.util';
import { emptyTablesLast, phaseLabel, tableActivity } from './table-activity.util';
import { TablePlayersComponent } from './table-players/table-players';
import { environment } from '../../environments/environment';

function tablePasswordsMatch(group: AbstractControl): ValidationErrors | null {
  const pw  = group.get('password')?.value as string | null;
  const cpw = group.get('confirmPassword')?.value as string | null;
  if (!pw) return null;
  return pw === cpw ? null : { passwordsMismatch: true };
}

@Component({
  selector: 'app-lobby',
  imports: [ReactiveFormsModule, FormsModule, NavbarComponent, FooterComponent, EntryModeModalComponent, CompleteRegistrationModalComponent, StreakBarComponent, InstallAppBannerComponent, SceneBackgroundComponent, TablePlayersComponent],
  templateUrl: './lobby.html',
  styleUrl: './lobby.scss',
})
export class LobbyComponent implements OnInit, OnDestroy {
  private readonly http      = inject(HttpClient);
  private readonly router    = inject(Router);
  private readonly route     = inject(ActivatedRoute);
  private readonly fb        = inject(FormBuilder);
  private readonly toast     = inject(ToastService);
  readonly auth               = inject(AuthService);
  readonly hub                = inject(GameHubService);
  private readonly chatHub    = inject(ChatHubService);
  readonly friends            = inject(FriendsService);
  readonly streak             = inject(StreakService);
  private readonly kibikState = inject(KibikStateService);

  tables    = signal<TableSummary[]>([]);
  loading   = signal(true);
  pollStale = signal(false);

  showCreateDialog  = signal(false);
  creating          = signal(false);
  showUserDropdown  = signal(false);
  createError      = signal<string | null>(null);
  joiningId        = signal<string | null>(null);

  showCreatePassword        = signal(false);
  showConfirmTablePassword  = signal(false);
  showJoinPassword: Record<string, boolean> = {};

  // Entry-mode modal (Play or Watch)
  entryModeTable = signal<TableSummary | null>(null);

  showUpgradeModal   = signal(false);
  upgradeModalReason = signal<'manual' | 'zero-chips'>('manual');

  readonly createForm = this.fb.group({
    anteAmount:          [10,   [Validators.required, Validators.min(1), Validators.max(100_000)]],
    maxBlindCircles:     [2,    [Validators.required, Validators.min(1), Validators.max(2)]],
    maxPlayers:          [9,    [Validators.required, Validators.min(2), Validators.max(9)]],
    maxBuyIn:            [null as number | null],
    threeSevensVariant:  ['SevensBeat' as ThreeSevensVariant, Validators.required],
    twoSevensEnabled:    [false],
    cardRevealPolicy:    ['AutoReveal' as CardRevealPolicy],
    password:            [null as string | null],
    confirmPassword:     [null as string | null],
    name:                [null as string | null],
    allowKibik:          [true],
  }, { validators: tablePasswordsMatch });

  joinChips:     Record<string, number> = {};
  joinPasswords: Record<string, string> = {};

  readonly friendIds = computed(() =>
    new Set(this.friends.friends().map(f => f.friendId))
  );

  bannerDismissed = signal(false);

  readonly hasHouseTables = computed(() => this.tables().some(t => t.isHouseTable));

  readonly tableGroups = computed((): { type: 'mine'|'friends'|'house'|'private'|'public'; label: string; tables: TableSummary[] }[] => {
    const myId      = this.auth.playerId();
    const all       = emptyTablesLast(this.tables());
    const friendIds = this.friendIds();
    const mine    = all.filter(t => t.adminId === myId);
    const friendT = all.filter(t => t.adminId !== myId && friendIds.has(t.creatorId));
    const house   = all.filter(t => t.isHouseTable && !friendIds.has(t.creatorId));
    const priv    = all.filter(t => !t.isHouseTable && t.hasPassword  && t.adminId !== myId && !friendIds.has(t.creatorId));
    const pub     = all.filter(t => !t.isHouseTable && !t.hasPassword && t.adminId !== myId && !friendIds.has(t.creatorId));
    return [
      { type: 'mine'    as const, label: 'Твоята маса',       tables: mine    },
      { type: 'friends' as const, label: 'Маси на приятели',  tables: friendT },
      { type: 'house'   as const, label: 'Официални маси',    tables: house   },
      { type: 'private' as const, label: 'Частни маси',       tables: priv    },
      { type: 'public'  as const, label: 'Маси на играчи',    tables: pub     },
    ].filter(g => g.tables.length > 0);
  });

  private pollSub?: Subscription;
  private hubSub?: Subscription;
  private variantSub?: Subscription;
  private joinNotifSub?: Subscription;

  ngOnInit(): void {
    if (!this.auth.isGuest()) {
      this.friends.loadFriends();
      this.streak.refresh().then(() => this.streak.claim());
    }
    this.loadTables();
    this.pollSub = interval(5000)
      .pipe(switchMap(() => this.http.get<TableSummary[]>(`${environment.gameApiUrl}/tables`)))
      .subscribe({
        next:  t => { this.tables.set(t); this.pollStale.set(false); },
        error: () => this.pollStale.set(true),
      });

    this.variantSub = this.createForm.get('threeSevensVariant')!.valueChanges.subscribe(variant => {
      const twoSevens = this.createForm.get('twoSevensEnabled')!;
      if (variant === 'Standard') {
        twoSevens.setValue(false);
        twoSevens.disable();
      } else {
        twoSevens.enable();
      }
    });

    this.hubSub = this.hub.tableUpdated$.subscribe(state => {
      const myId = this.auth.playerId();
      if (!myId) return;
      const iCreated  = state.creatorId === myId;
      const isSitting = state.seats.some(s => s.playerId === myId);
      if (!iCreated && !isSitting) return;

      const excludePlayerIds = state.seats.map(s => s.playerId);
      if (iCreated) {
        this.chatHub.notifyFriendCreatedTable(state.tableId, state.name, excludePlayerIds).catch(() => {});
      } else {
        this.chatHub.notifyFriendJoinedTable(state.tableId, state.name, excludePlayerIds).catch(() => {});
      }
      this.router.navigate(['/table', state.tableId]);
    });

    this.joinNotifSub = this.route.queryParamMap.subscribe(params => {
      const tableId = params.get('joinTable');
      if (tableId) this.handleJoinFromNotification(tableId);
    });
  }

  ngOnDestroy(): void {
    this.pollSub?.unsubscribe();
    this.hubSub?.unsubscribe();
    this.variantSub?.unsubscribe();
    this.joinNotifSub?.unsubscribe();
  }

  discoverTables(excludeTableId: string): Observable<DiscoverTableEntry[]> {
    return this.http.get<DiscoverTableEntry[]>(
      `${environment.gameApiUrl}/tables/discover?excludeTableId=${excludeTableId}`
    );
  }

  private handleJoinFromNotification(tableId: string): void {
    const checkInterval = setInterval(() => {
      const target = this.tables().find(t => t.tableId === tableId);
      if (!target) return;

      clearInterval(checkInterval);

      setTimeout(() => {
        const el = document.querySelector(`[data-table-id="${tableId}"]`);
        el?.scrollIntoView({ behavior: 'smooth', block: 'center' });
        el?.classList.add('table-card--highlighted');
        setTimeout(() => el?.classList.remove('table-card--highlighted'), 3500);
      }, 100);

      const defaultChips = Math.max(target.anteAmount * 10, 100);
      this.joinChips[tableId] = defaultChips;

      this.toast.info('Намерихме масата на приятел — въведи стотинки и натисни Влез');
    }, 200);

    setTimeout(() => clearInterval(checkInterval), 5000);
  }

  private loadTables(): void {
    this.loading.set(true);
    this.http.get<TableSummary[]>(`${environment.gameApiUrl}/tables`).subscribe({
      next:  t => { this.tables.set(t); this.loading.set(false); },
      error: () => { this.toast.error('Неуспешно зареждане на масите.'); this.loading.set(false); },
    });
  }

  openCreate(): void {
    if (this.auth.isGuest()) {
      this.upgradeModalReason.set('manual');
      this.showUpgradeModal.set(true);
      return;
    }
    this.createForm.get('twoSevensEnabled')!.enable();
    this.createForm.reset({
      anteAmount: 10, maxBlindCircles: 2, maxPlayers: 9, maxBuyIn: null,
      threeSevensVariant: 'SevensBeat', twoSevensEnabled: false,
      cardRevealPolicy: 'AutoReveal',
      password: null, confirmPassword: null, name: null, allowKibik: true,
    });
    this.createError.set(null);
    this.showCreatePassword.set(false);
    this.showConfirmTablePassword.set(false);
    this.showCreateDialog.set(true);
  }

  closeCreate(): void {
    this.showCreateDialog.set(false);
  }

  async onCreateSubmit(): Promise<void> {
    if (this.createForm.invalid || this.creating()) return;
    if (this.auth.chips() <= 0) {
      this.createError.set('Нямаш достатъчно стотинки, за да създадеш маса.');
      return;
    }
    this.creating.set(true);
    this.createError.set(null);

    const v = this.createForm.getRawValue();
    const req: CreateTableRequest = {
      anteAmount:         v.anteAmount!,
      maxBlindCircles:    v.maxBlindCircles!,
      maxPlayers:         v.maxPlayers!,
      maxBuyIn:           v.maxBuyIn ?? null,
      threeSevensVariant: v.threeSevensVariant as ThreeSevensVariant,
      twoSevensEnabled:   !!v.twoSevensEnabled,
      cardRevealPolicy:   (v.cardRevealPolicy ?? 'AutoReveal') as CardRevealPolicy,
      password:           v.password || null,
      name:               v.name || null,
      allowKibik:         v.allowKibik ?? true,
    };

    try {
      await this.hub.createTable(req);
      // navigation happens in hubSub when TableUpdated fires
      this.showCreateDialog.set(false);
    } catch (err: unknown) {
      this.createError.set(friendlyHubError(err, 'Грешка при създаване на маса.'));
      this.creating.set(false);
    }
  }

  openEntryModal(table: TableSummary): void {
    this.entryModeTable.set(table);
  }

  onEntryModeSelected(mode: 'play' | 'watch', table: TableSummary): void {
    this.entryModeTable.set(null);
    if (mode === 'watch') {
      this.watchTable(table);
    } else {
      void this.joinTable(table);
    }
  }

  async watchTable(table: TableSummary): Promise<void> {
    try {
      await this.hub.watchTable(table.tableId, this.joinPasswords[table.tableId] || undefined);
      this.kibikState.addTable(table.tableId, table.name);
    } catch (err: unknown) {
      this.toast.error(friendlyHubError(err, 'Грешка при свързване като кибик.'));
    }
  }

  async joinTable(table: TableSummary): Promise<void> {
    if (this.joiningId()) return;
    if (this.auth.isGuest() && this.auth.chips() <= 0) {
      this.upgradeModalReason.set('zero-chips');
      this.showUpgradeModal.set(true);
      return;
    }
    const chips = this.joinChips[table.tableId] ?? 100;
    if (!chips || chips < 1) {
      this.toast.error('Въведи валиден брой стотинки (минимум 1).');
      return;
    }
    if (chips > this.auth.chips()) {
      this.toast.error('Нямаш достатъчно стотинки.');
      return;
    }
    if (table.maxBuyIn !== null && chips > table.maxBuyIn) {
      this.toast.error(`Тази маса позволява максимум ${table.maxBuyIn} стотинки.`);
      return;
    }
    this.joiningId.set(table.tableId);
    try {
      await this.hub.joinTable(table.tableId, chips, this.joinPasswords[table.tableId] || undefined);
      // navigation happens in hubSub when TableUpdated fires
    } catch (err: unknown) {
      this.toast.error(friendlyHubError(err, 'Грешка при присъединяване.'));
      this.joiningId.set(null);
    }
  }

  readonly phaseLabel = phaseLabel;
  readonly tableActivity = tableActivity;

  variantLabel(v: string): string {
    return v === 'SevensBeat' ? '34 т.' : v === 'AcesBeat' ? '32.5 т.' : '21 т.';
  }

  trackById(_: number, t: TableSummary): string { return t.tableId; }
}
