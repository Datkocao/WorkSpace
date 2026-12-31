import { HttpClient } from '@angular/common/http';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { environment } from '../../../environments/environment';

interface Notice {
  id: string;
  organizationId: string;
  kind: string;
  data: { projectId: string; taskId: string; title: string; actorName: string };
  readAt: string | null;
}

const TEXT: Partial<Record<string, string>> = {
  'task.assigned': 'đã giao việc', 'task.submitted': 'đã nộp', 'task.approved': 'đã duyệt',
  'task.returned': 'đã trả lại',
};

@Component({
  selector: 'app-notification-bell',
  template: `
    <button (click)="opened.set(!opened())">Thông báo{{ unread() ? ' (' + unread() + ')' : '' }}</button>
    @if (opened()) {
      <div class="panel">
        @for (n of items(); track n.id) {
          <button [class.unread]="!n.readAt" (click)="open(n)">
            {{ n.data.actorName }} {{ text[n.kind] }}: {{ n.data.title }}
          </button>
        } @empty { <p>Chưa có thông báo.</p> }
      </div>
    }
  `,
  styles: `
    :host { position: relative; }
    :host > button { width: 100%; text-align: left; border: 0; }
    .panel { position: absolute; left: 0; top: 110%; z-index: 30; width: 18rem; max-height: 22rem; overflow-y: auto;
      background: var(--surface); color: var(--text); border: 1px solid var(--border); box-shadow: 0 8px 30px #0003; border-radius: 8px; }
    .panel button { display: block; width: 100%; text-align: left; background: none; color: inherit;
      border: 0; padding: .6rem; }
    .panel .unread { font-weight: 700; }
    p { padding: .6rem; }
    @media (max-width: 768px) { .panel { position: fixed; inset: auto .5rem 4rem; width: auto; } }
  `,
})
export class NotificationBellComponent {
  private http = inject(HttpClient);
  private router = inject(Router);
  private url = `${environment.apiUrl}/me/notifications`;
  readonly items = signal<Notice[]>([]);
  readonly unread = signal(0);
  readonly opened = signal(false);
  readonly text = TEXT;

  constructor() {
    this.load();
    const timer = setInterval(() => this.load(), 30_000);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  load() {
    this.http.get<{ unread: number; items: Notice[] }>(this.url).subscribe({
      next: (x) => {
        this.items.set(x.items);
        this.unread.set(x.unread);
      },
      error: () => {},
    });
  }

  open(n: Notice) {
    this.opened.set(false);
    this.http.post(`${this.url}/${n.id}/read`, null).subscribe(() => this.load());
    const link = `/organizations/${n.organizationId}/projects/${n.data.projectId}?task=${n.data.taskId}`;
    // Đi vòng qua trang chủ để bảng được tạo lại khi chuyển sang dự án khác.
    this.router.navigateByUrl('/', { skipLocationChange: true }).then(() => this.router.navigateByUrl(link));
  }
}
