import { Component, inject } from '@angular/core';
import { Router, RouterLink, RouterLinkActive } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { NotificationBellComponent } from './notification-bell.component';
import { applyTheme, dark } from '../../core/theme';

@Component({
  selector: 'app-header',
  imports: [RouterLink, RouterLinkActive, NotificationBellComponent],
  template: `
    <strong class="brand">WorkSpace</strong>
    <nav>
      <a routerLink="/" routerLinkActive="on" [routerLinkActiveOptions]="{ exact: true }">Dự án</a>
      <app-notification-bell />
      <a routerLink="/profile" routerLinkActive="on">Hồ sơ</a>
    </nav>
    <div class="tools">
      <button (click)="toggle()">{{ dark() ? 'Nền sáng' : 'Nền tối' }}</button>
      <button (click)="logout()">Đăng xuất</button>
    </div>
  `,
  styles: `
    :host { display: flex; flex-direction: column; gap: 1rem; padding: 1.25rem .75rem;
      background: var(--surface); border-right: 1px solid var(--border); }
    .brand { padding: 0 .75rem; font-size: 1.1rem; }
    nav, .tools { display: flex; flex-direction: column; gap: .25rem; }
    a { padding: .6rem .75rem; border-radius: 8px; color: var(--text); text-decoration: none; }
    a.on { background: var(--subtle); font-weight: 600; }
    .tools { border-top: 1px solid var(--border); padding-top: 1rem; }
    @media (max-width: 768px) {
      :host { flex-direction: row; justify-content: space-between; align-items: center; padding: .75rem 1rem;
        border-right: 0; border-bottom: 1px solid var(--border); }
      .brand { padding: 0; }
      .tools { flex-direction: row; border: 0; padding: 0; }
      nav { position: fixed; inset: auto 0 0; z-index: 20; flex-direction: row; justify-content: space-around;
        align-items: center; background: var(--surface); border-top: 1px solid var(--border);
        padding: .4rem 0 calc(.4rem + env(safe-area-inset-bottom)); }
    }
  `,
})
export class HeaderComponent {
  readonly auth = inject(AuthService);
  private router = inject(Router);
  readonly dark = dark;

  toggle() {
    applyTheme(!dark());
  }

  logout() {
    this.auth.logout().subscribe({ complete: () => this.router.navigateByUrl('/login') });
  }
}
