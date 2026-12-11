import { Component, inject } from '@angular/core';
import { StreakService } from '../../../services/streak.service';

@Component({
  selector: 'app-streak-bar',
  standalone: true,
  template: `
    @if (streak.status(); as s) {
      <div class="streak-bar" [class.streak-bar--locked]="!s.claimedToday && !s.canClaim">
        <div class="streak-bar__segments">
          @for (entry of s.ladder; track entry.day) {
            <span
              class="streak-bar__segment"
              [class.streak-bar__segment--filled]="entry.day <= s.streakDay"
              [class.streak-bar__segment--current]="entry.day === s.streakDay"
              [title]="'Ден ' + entry.day + ' · +' + entry.amount + ' ст.'"
            ></span>
          }
        </div>
        @if (!s.claimedToday && !s.canClaim) {
          <p class="streak-bar__text streak-bar__text--hint">Изиграй една ръка, за да вземеш бонуса</p>
        } @else {
          <p class="streak-bar__text">Ден {{ s.streakDay }} от 7 · утре +{{ s.nextAmount }}</p>
        }
      </div>
    }
  `,
  styles: [`
    .streak-bar { display: flex; flex-direction: column; gap: .4rem; }
    .streak-bar__segments { display: flex; gap: .3rem; }
    .streak-bar__segment {
      flex: 1; height: 8px; border-radius: 4px;
      background: rgba(255,255,255,.12);
    }
    .streak-bar__segment--filled { background: #e8c86a; }
    .streak-bar__segment--current {
      animation: streak-bar-pulse 1.6s ease-in-out infinite;
    }
    .streak-bar__text {
      margin: 0; font-size: .8rem; color: #e8c86a; font-weight: 600;
    }
    .streak-bar--locked .streak-bar__segment--filled { background: rgba(232,200,106,.35); }
    .streak-bar--locked .streak-bar__text--hint { color: rgba(255,255,255,.6); font-weight: 400; }
    @keyframes streak-bar-pulse {
      0%, 100% { box-shadow: 0 0 0 0 rgba(232,200,106,.55); }
      50%      { box-shadow: 0 0 0 4px rgba(232,200,106,0); }
    }
  `],
})
export class StreakBarComponent {
  readonly streak = inject(StreakService);
}
