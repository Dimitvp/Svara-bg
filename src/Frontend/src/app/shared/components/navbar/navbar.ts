import { Component, Input, OnInit, computed, inject, signal } from '@angular/core';
import { Location, NgStyle } from '@angular/common';
import { RouterLink } from '@angular/router';
import { DecimalPipe } from '@angular/common';
import { AuthService } from '../../../auth/auth.service';
import { ChatHubService } from '../../../services/chat-hub.service';
import { FriendsService } from '../../../services/friends.service';
import { StreakService } from '../../../services/streak.service';
import { avatarPositionStyle } from '../../../../app/profile/profile';
import { CompleteRegistrationModalComponent } from '../complete-registration-modal/complete-registration-modal';
import { StreakBarComponent } from '../streak-bar/streak-bar';
import { SoundToggleComponent } from '../sound-toggle/sound-toggle';
import { SceneMotion, SceneMotionService } from '../../services/scene-motion.service';

const SCENE_MOTION_LABELS: Record<SceneMotion, string> = { auto: 'Авто', on: 'Вкл', off: 'Изкл' };

@Component({
  selector:    'app-navbar',
  imports:     [RouterLink, DecimalPipe, NgStyle, CompleteRegistrationModalComponent, StreakBarComponent, SoundToggleComponent],
  templateUrl: './navbar.html',
  styleUrl:    './navbar.scss',
})
export class NavbarComponent implements OnInit {
  @Input() showBack = true;

  private readonly location = inject(Location);

  readonly auth               = inject(AuthService);
  readonly chatHub            = inject(ChatHubService);
  readonly friends            = inject(FriendsService);
  readonly streak             = inject(StreakService);
  readonly showDropdown       = signal(false);
  readonly showUpgradeModal   = signal(false);
  readonly showStreakPopover  = signal(false);

  private readonly sceneMotion = inject(SceneMotionService);
  readonly sceneMotionLabel = computed(() => SCENE_MOTION_LABELS[this.sceneMotion.mode()]);

  back(): void { this.location.back(); }

  cycleSceneMotion(): void {
    const order: SceneMotion[] = ['auto', 'on', 'off'];
    const next = order[(order.indexOf(this.sceneMotion.mode()) + 1) % order.length];
    this.sceneMotion.setMode(next);
  }

  readonly navbarAvatarStyle = computed(() => {
    if (!this.auth.avatarUrl()) return {};
    return avatarPositionStyle(26, this.auth.avatarOffsetX(), this.auth.avatarOffsetY(), this.auth.avatarZoom());
  });

  ngOnInit(): void {
    if (this.auth.isAuthenticated() && !this.auth.isGuest()) {
      this.friends.loadFriends().catch(() => {});
      this.streak.refresh().catch(() => {});
    }
  }
}
