import { Component, OnInit } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AuthService } from '../auth.service';
import { ToastService } from '../../shared/services/toast.service';

@Component({
  selector: 'app-login',
  imports: [RouterLink],
  templateUrl: './login.html',
  styleUrl: './login.scss',
})
export class LoginComponent implements OnInit {
  constructor(
    readonly auth:            AuthService,
    private readonly route:   ActivatedRoute,
    private readonly router:  Router,
    private readonly toast:   ToastService,
  ) {}

  ngOnInit(): void {
    // Landed here after a failed login callback (e.g. the authorization code was
    // already used — happens if the callback page gets reloaded/resubmitted, such as
    // from rapid refreshing). Without this the user just sees the login page again
    // with no indication anything happened, and may keep retrying the same broken flow.
    if (this.route.snapshot.queryParamMap.get('authError')) {
      this.toast.error('Влизането не бе успешно. Изчакай малко и опитай отново.');
      this.router.navigate([], { queryParams: {}, replaceUrl: true });
    }
  }

  onLogin(): void {
    this.auth.startLogin();
  }
}
