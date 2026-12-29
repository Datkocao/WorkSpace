import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Organization } from '../../../models/organization.model';
import { MyInvitationsComponent } from '../my-invitations.component';
import { OrganizationService } from '../organization.service';

@Component({
  selector: 'app-organization-list',
  imports: [FormsModule, RouterLink, MyInvitationsComponent],
  templateUrl: './organization-list.component.html',
})
export class OrganizationListComponent {
  private api = inject(OrganizationService);
  readonly items = signal<Organization[] | null>(null);
  readonly error = signal('');
  name = '';

  constructor() {
    this.load();
  }

  load() {
    this.api.list().subscribe({
      next: (x) => this.items.set(x),
      error: (e) => this.error.set(e.error?.message ?? 'Không tải được danh sách.'),
    });
  }

  create() {
    const name = this.name.trim();
    if (!name) return;
    this.name = '';
    this.error.set('');
    this.api.create(name).subscribe({
      next: () => this.load(),
      error: (e) => this.error.set(e.error?.message ?? 'Không tạo được tổ chức.'),
    });
  }
}
