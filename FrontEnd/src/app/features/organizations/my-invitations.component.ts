import { HttpClient } from '@angular/common/http';
import { Component, inject, output, signal } from '@angular/core';
import { environment } from '../../../environments/environment';
import { Role } from '../../models/organization.model';

interface MyInvitation {
  id: string;
  organizationName: string;
  role: Role;
}

@Component({
  selector: 'app-my-invitations',
  template: `
    @if (items().length) {
      <h2>Lời mời dành cho bạn</h2>
      @for (i of items(); track i.id) {
        <div class="row item">
          <span><strong>{{ i.organizationName }}</strong> <small>{{ i.role }}</small></span>
          <span class="row">
            <button (click)="respond(i, 'accept')">Tham gia</button>
            <button (click)="respond(i, 'decline')">Từ chối</button>
          </span>
        </div>
      }
    }
    @if (error()) { <p class="error">{{ error() }}</p> }
  `,
})
export class MyInvitationsComponent {
  private http = inject(HttpClient);
  private url = `${environment.apiUrl}/me/invitations`;

  readonly accepted = output<void>();
  readonly items = signal<MyInvitation[]>([]);
  readonly error = signal('');

  constructor() {
    this.load();
  }

  load() {
    this.http.get<MyInvitation[]>(this.url).subscribe({
      next: (x) => this.items.set(x),
      error: () => this.error.set('Không tải được lời mời.'),
    });
  }

  respond(invitation: MyInvitation, action: 'accept' | 'decline') {
    if (action === 'decline' && !confirm(`Từ chối lời mời vào ${invitation.organizationName}?`)) return;
    this.error.set('');
    this.http.post(`${this.url}/${invitation.id}/${action}`, null).subscribe({
      next: () => {
        this.load();
        if (action === 'accept') this.accepted.emit();
      },
      error: (e) => {
        this.error.set(e.error?.message ?? 'Thao tác thất bại.');
        this.load();
      },
    });
  }
}
