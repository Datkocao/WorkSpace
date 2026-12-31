import { CdkDrag, CdkDragDrop, CdkDropList, CdkDropListGroup } from '@angular/cdk/drag-drop';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { HubConnectionBuilder } from '@microsoft/signalr';
import { Observable, firstValueFrom } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { Member, Role } from '../../../models/organization.model';
import { Project, ProjectMember } from '../../../models/project.model';
import { Column, PRIORITIES, Task } from '../../../models/task.model';
import { OrganizationService } from '../../organizations/organization.service';
import { ProjectService } from '../../projects/project.service';
import { TaskCardComponent } from '../task-card/task-card.component';
import { TaskDetailComponent } from '../task-detail/task-detail.component';
import { TaskService } from '../task.service';

@Component({
  selector: 'app-board-view',
  imports: [CdkDrag, CdkDropList, CdkDropListGroup, FormsModule, RouterLink,
    TaskCardComponent, TaskDetailComponent],
  templateUrl: './board-view.component.html',
  styleUrl: './board-view.component.css',
})
export class BoardViewComponent {
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private auth = inject(AuthService);
  readonly orgId = this.route.snapshot.paramMap.get('id')!;
  readonly projectId = this.route.snapshot.paramMap.get('projectId')!;
  private api = inject(TaskService).for(this.orgId, this.projectId);
  private query = toSignal(this.route.queryParamMap);

  readonly project = signal<Project | null>(null);
  readonly columns = signal<Column[]>([]);
  readonly people = signal<Member[]>([]);
  readonly members = signal<ProjectMember[]>([]);
  readonly message = signal('');
  readonly tick = signal(0);
  readonly search = signal('');
  readonly assignee = signal('');
  readonly priority = signal('');
  readonly mine = signal(false);
  readonly priorities = Object.entries(PRIORITIES);
  private orgRole = signal<Role | undefined>(undefined);
  /** Owner/Admin của tổ chức hoặc Manager của dự án. */
  readonly canManage = computed(() =>
    this.orgRole() === 'Owner' || this.orgRole() === 'Admin' ||
    this.members().some((m) => m.userId === this.auth.user()?.id && m.role === 'Manager'));

  readonly all = computed(() => this.columns().flatMap((c) => c.tasks));
  readonly readonly = computed(() => this.project()?.status !== 'Active');
  readonly openTask = computed(() => this.all().find((t) => t.id === this.query()?.get('task')));

  /** Chỉ hiện việc cha; việc cha được giữ lại nếu chính nó hoặc việc con khớp bộ lọc. */
  readonly view = computed(() => {
    const text = this.search().trim().toLowerCase();
    const who = this.mine() ? this.auth.user()?.id : this.assignee();
    const matches = (t: Task) =>
      (!text || t.title.toLowerCase().includes(text)) &&
      (!who || t.assigneeUserId === who) &&
      (!this.priority() || t.priority === this.priority());
    return this.columns().map((c) => ({
      ...c,
      tasks: c.tasks.filter((t) => !t.parentTaskId &&
        (matches(t) || this.all().some((s) => s.parentTaskId === t.id && matches(s)))),
    }));
  });

  constructor() {
    const organizations = inject(OrganizationService);
    const projects = inject(ProjectService);
    projects.get(this.orgId, this.projectId).subscribe({
      next: (p) => this.project.set(p),
      error: () => this.message.set('Không tìm thấy dự án.'),
    });
    projects.members(this.orgId, this.projectId).subscribe((x) => this.members.set(x));
    organizations.members(this.orgId).subscribe((x) => this.people.set(x));
    organizations.list().subscribe((list) =>
      this.orgRole.set(list.find((o) => o.id === this.orgId)?.myRole));
    this.load();
    this.connect(inject(DestroyRef));
  }

  private connect(destroy: DestroyRef) {
    const hub = new HubConnectionBuilder()
      .withUrl('/api/v1/hubs/board', { accessTokenFactory: () => this.token() })
      .withAutomaticReconnect()
      .build();
    const changed = () => {
      this.load();
      this.tick.update((n) => n + 1);
    };
    for (const name of ['task.created', 'task.updated', 'task.moved', 'task.deleted', 'comment.changed']) {
      hub.on(name, changed);
    }
    const join = () => hub.invoke('JoinProject', this.orgId, this.projectId);
    hub.onreconnected(() => join().then(changed));
    const started = hub.start().then(join).catch(() =>
      this.message.set('Không kết nối được realtime, hãy tải lại trang để cập nhật.'));
    destroy.onDestroy(() => started.finally(() => hub.stop()));
  }

  /** Lấy token còn hạn cho SignalR. */
  private async token() {
    const token = this.auth.accessToken!;
    const payload = token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/');
    if (JSON.parse(atob(payload)).exp * 1000 < Date.now() + 30_000) {
      await firstValueFrom(this.auth.refresh());
    }
    return this.auth.accessToken!;
  }

  load() {
    this.api.board().subscribe({
      next: (x) => this.columns.set(x),
      error: (e) => this.message.set(e.error?.message ?? 'Không tải được bảng.'),
    });
  }

  readonly canApprove = computed(() =>
    this.members().some((m) => m.userId === this.auth.user()?.id && m.role === 'Manager'));
  readonly nameOf = (userId: string) => this.name(userId);

  name(userId: string | null) {
    return this.people().find((p) => p.userId === userId)?.fullName ?? '';
  }

  subtasks(id: string) {
    return this.all().filter((t) => t.parentTaskId === id);
  }

  doneCount(id: string) {
    return this.subtasks(id).filter((t) => t.completedAt).length;
  }

  readonly editing = signal('');
  readonly deleting = signal('');
  moveTo = '';
  readonly working = computed(() => this.columns().filter((c) => !c.isDone));

  addColumn(input: HTMLInputElement) {
    const name = input.value.trim();
    if (!name) return;
    input.value = '';
    this.changeColumns(this.api.addColumn(name));
  }

  rename(column: Column, value: string) {
    if (this.editing() !== column.id) return;
    this.editing.set('');
    const name = value.trim();
    if (name && name !== column.name) this.changeColumns(this.api.renameColumn(column.id, name));
  }

  shift(column: Column, step: number) {
    const ids = this.working().map((c) => c.id);
    const from = ids.indexOf(column.id);
    const to = from + step;
    if (to < 0 || to >= ids.length) return;
    [ids[from], ids[to]] = [ids[to], ids[from]];
    this.changeColumns(this.api.reorderColumns(ids));
  }

  askRemove(column: Column) {
    // Đếm cả việc con và việc đang bị bộ lọc ẩn.
    if (this.columns().find((c) => c.id === column.id)?.tasks.length) {
      this.moveTo = this.working().find((c) => c.id !== column.id)?.id ?? '';
      this.deleting.set(column.id);
    } else if (confirm(`Xóa cột "${column.name}"?`)) {
      this.changeColumns(this.api.removeColumn(column.id, ''));
    }
  }

  confirmRemove(column: Column) {
    this.deleting.set('');
    this.changeColumns(this.api.removeColumn(column.id, this.moveTo));
  }

  private changeColumns(request: Observable<unknown>) {
    this.message.set('');
    request.subscribe({
      next: () => this.load(),
      error: (e) => {
        this.message.set(e.error?.message ?? 'Không cập nhật được cột.');
        this.load();
      },
    });
  }

  add(column: Column, input: HTMLInputElement) {
    const title = input.value.trim();
    if (!title) return;
    input.value = '';
    this.message.set('');
    this.api.create(column.id, title).subscribe({
      next: () => this.load(),
      error: (e) => this.message.set(e.error?.message ?? 'Không tạo được công việc.'),
    });
  }

  drop(event: CdkDragDrop<Column>) {
    const task: Task = event.item.data;
    const target = event.container.data;
    if (event.previousContainer === event.container && event.previousIndex === event.currentIndex) return;
    const others = target.tasks.filter((t) => t.id !== task.id);
    const after = others[event.currentIndex - 1]?.id ?? null;

    // Cập nhật màn hình ngay, sau đó tải lại theo server.
    this.columns.update((cols) => cols.map((c) => {
      const tasks = c.tasks.filter((t) => t.id !== task.id);
      if (c.id === target.id) {
        const at = after ? tasks.findIndex((t) => t.id === after) + 1 : 0;
        tasks.splice(at, 0, { ...task, columnId: c.id });
      }
      return { ...c, tasks };
    }));
    this.message.set('');
    this.api.move(task, target.id, after).subscribe({
      next: () => this.load(),
      error: (e) => {
        this.message.set(e.error?.message ?? 'Không chuyển được công việc.');
        this.load();
      },
    });
  }

  open(id: string | null) {
    this.router.navigate([], { relativeTo: this.route, queryParams: { task: id } });
  }
}
