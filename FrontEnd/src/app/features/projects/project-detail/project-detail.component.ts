import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { Member, Role } from '../../../models/organization.model';
import { Project, ProjectMember, ProjectRole } from '../../../models/project.model';
import { OrganizationService } from '../../organizations/organization.service';
import { ProjectService } from '../project.service';

@Component({
  selector: 'app-project-detail',
  imports: [FormsModule, RouterLink],
  templateUrl: './project-detail.component.html',
})
export class ProjectDetailComponent {
  private api = inject(ProjectService);
  private organizations = inject(OrganizationService);
  private me = inject(AuthService).user;
  private params = inject(ActivatedRoute).snapshot.paramMap;
  readonly orgId = this.params.get('id')!;
  private id = this.params.get('projectId')!;

  readonly project = signal<Project | null>(null);
  readonly members = signal<ProjectMember[]>([]);
  private orgMembers = signal<Member[]>([]);
  private orgRole = signal<Role | undefined>(undefined);
  readonly message = signal('');

  readonly canManage = computed(() =>
    this.orgRole() === 'Owner' || this.orgRole() === 'Admin' ||
    this.members().some((m) => m.userId === this.me()?.id && m.role === 'Manager'));
  readonly candidates = computed(() =>
    this.orgMembers().filter((o) => !this.members().some((m) => m.userId === o.userId)));
  userId = '';
  role: ProjectRole = 'Member';

  constructor() {
    this.organizations.list().subscribe((list) =>
      this.orgRole.set(list.find((o) => o.id === this.orgId)?.myRole));
    
    this.organizations.members(this.orgId).subscribe((x) => this.orgMembers.set(x));
    this.load();
  }

  load() {
    const fail = (e: any) => this.message.set(e.error?.message ?? 'Không tải được dự án.');
    this.api.get(this.orgId, this.id).subscribe({ next: (p) => this.project.set(p), error: fail });
    this.api.members(this.orgId, this.id).subscribe({ next: (x) => this.members.set(x), error: fail });
  }

  save() {
    this.run(this.api.update(this.orgId, this.project()!), 'Đã lưu.');
  }

  add() {
    if (!this.userId) return;
    this.setRole(this.userId, this.role);
    this.userId = '';
  }

  setRole(userId: string, role: ProjectRole) {
    this.run(this.api.setMember(this.orgId, this.id, userId, role), 'Đã cập nhật thành viên.');
  }

  remove(m: ProjectMember) {
    if (!confirm(`Xóa ${m.fullName} khỏi dự án?`)) return;
    this.run(this.api.removeMember(this.orgId, this.id, m.userId), 'Đã xóa.');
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
