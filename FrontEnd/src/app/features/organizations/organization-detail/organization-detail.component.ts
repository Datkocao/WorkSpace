import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { Invitation, Member, Organization, Role } from '../../../models/organization.model';
import { ProjectListComponent } from '../../projects/project-list/project-list.component';
import { OrganizationService } from '../organization.service';

@Component({
  selector: 'app-organization-detail',
  imports: [FormsModule, RouterLink, ProjectListComponent],
  templateUrl: './organization-detail.component.html',
})
export class OrganizationDetailComponent {
  private api = inject(OrganizationService);
  private router = inject(Router);
  readonly me = inject(AuthService).user;
  private id = inject(ActivatedRoute).snapshot.paramMap.get('id')!;

  readonly org = signal<Organization | undefined>(undefined);
  readonly members = signal<Member[]>([]);
  readonly invitations = signal<Invitation[]>([]);
  readonly message = signal('');
  readonly myRole = computed(() => this.org()?.myRole);
  readonly canManage = computed(() => this.myRole() === 'Owner' || this.myRole() === 'Admin');
  readonly tab = signal<'projects' | 'members'>('projects');
  email = '';
  role: Role = 'Member';

  constructor() {
    this.load();
  }

  load() {
    this.api.list().subscribe((list) => {
      this.org.set(list.find((o) => o.id === this.id));
      if (!this.org()) {
        this.router.navigateByUrl('/');
        return;
      }
      this.api.members(this.id).subscribe((x) => this.members.set(x));
      if (this.canManage()) this.api.invitations(this.id).subscribe((x) => this.invitations.set(x));
    });
  }

  canRemove(m: Member) {
    return m.userId === this.me()?.id || this.myRole() === 'Owner' ||
      (this.myRole() === 'Admin' && m.role === 'Member');
  }

  invite() {
    if (!this.email.trim()) return;
    this.run(this.api.invite(this.id, this.email.trim(), this.role), 'Đã gửi lời mời.');
    this.email = '';
  }

  changeRole(m: Member, role: Role) {
    this.run(this.api.changeRole(this.id, m.userId, role), 'Đã đổi vai trò.');
  }

  remove(m: Member) {
    const self = m.userId === this.me()?.id;
    if (!confirm(self ? 'Rời tổ chức này?' : `Xóa ${m.fullName} khỏi tổ chức?`)) return;
    this.run(this.api.remove(this.id, m.userId), 'Đã xóa.');
  }

  revoke(i: Invitation) {
    this.run(this.api.revoke(this.id, i.id), 'Đã hủy lời mời.');
  }

  private run(action: Observable<unknown>, done: string) {
    this.message.set('');
    action.subscribe({
      next: () => {
        this.message.set(done);
        this.load();
      },
      error: (e) => {
        this.message.set(e.error?.message ?? 'Thao tác thất bại.');
        this.load();
      },
    });
  }
}
