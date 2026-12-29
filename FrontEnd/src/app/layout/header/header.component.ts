import { Component, inject } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { NotificationBellComponent } from './notification-bell.component';

@Component({
  selector: 'app-header',
  imports: [RouterLink, NotificationBellComponent],
  template: `<header class="row">
    <a routerLink="/"><strong>WorkSpace</strong></a>
    <span>{{ auth.user()?.fullName }}</span>
    <app-notification-bell />
    <button (click)="logout()">Đăng xuất</button>
  </header>`,
})
export class HeaderComponent {
  readonly auth = inject(AuthService);
  private router = inject(Router);

  logout() {
    this.auth.logout().subscribe({ complete: () => this.router.navigateByUrl('/login') });
  }
}
