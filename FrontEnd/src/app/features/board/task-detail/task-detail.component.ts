import { Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Observable } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { ProjectMember } from '../../../models/project.model';
import { Activity, Attachment, Column, Comment, PRIORITIES, Task } from '../../../models/task.model';
import { TaskService } from '../task.service';

const ACTIONS: Partial<Record<string, string>> = {
  created: 'đã tạo việc', updated: 'đã sửa việc', moved: 'đã chuyển việc',
  submitted: 'đã gửi, hãy đợi PM phản hồi', approved: 'đã duyệt', returned: 'đã trả lại',
};

@Component({
  selector: 'app-task-detail',
  imports: [FormsModule],
  templateUrl: './task-detail.component.html',
  styles: `
    :host { position: fixed; top: 0; right: 0; bottom: 0; width: min(100%, 28rem); overflow-y: auto;
      box-sizing: border-box; background: var(--surface); box-shadow: -8px 0 30px #0002; padding: 1rem; z-index: 5; }
    label { display: grid; gap: .25rem; margin: .5rem 0; }
    textarea { font: inherit; }
    h3 { margin: 1.25rem 0 .5rem; font-size: 1rem; }
    .item { background: var(--subtle); }
  `,
})
export class TaskDetailComponent {
  private service = inject(TaskService);
  private auth = inject(AuthService);

  readonly orgId = input.required<string>();
  readonly projectId = input.required<string>();
  readonly task = input.required<Task>();
  readonly subtasks = input<Task[]>([]);
  readonly members = input<ProjectMember[]>([]);
  readonly columns = input<Column[]>([]);
  readonly readonly = input(false);
  readonly tick = input(0);
  readonly canManage = input(false);
  readonly canApprove = input(false);
  readonly nameOf = input.required<(userId: string) => string>();
  readonly changed = output<void>();
  readonly opened = output<string | null>();

  private api = computed(() => this.service.for(this.orgId(), this.projectId()));
  readonly me = computed(() => this.auth.user()?.id);
  readonly comments = signal<Comment[]>([]);
  readonly activities = signal<Activity[]>([]);
  readonly files = signal<Attachment[]>([]);
  readonly message = signal('');
  readonly priorities = Object.entries(PRIORITIES);
  readonly actions = ACTIONS;
  draft!: Task;
  comment = '';
  subtask = '';
  note = '';
  reason = '';

  constructor() {
    // Nạp bản nháp khi mở; realtime chỉ tải lại bình luận, lịch sử, tệp để không mất phần đang gõ.
    effect(() => {
      this.tick();
      untracked(() => {
        this.draft ??= { ...this.task() };
        this.loadExtra();
      });
    });
  }

  private loadExtra() {
    const id = this.task().id;
    this.api().comments(id).subscribe((x) => this.comments.set(x));
    this.api().activities(id).subscribe((x) => this.activities.set(x));
    this.api().files(id).subscribe((x) => this.files.set(x));
  }

  private run<T>(request: Observable<T>, ok?: (value: T) => void) {
    this.message.set('');
    request.subscribe({
      next: (value) => {
        ok?.(value);
        this.changed.emit();
        this.loadExtra();
      },
      error: (e) => {
        this.message.set(e.error?.message ?? 'Thao tác thất bại.');
        this.changed.emit();
      },
    });
  }

  save() {
    const body = { ...this.draft, dueDate: this.draft.dueDate || null };
    this.run(this.api().update(body), (saved) => {
      this.draft = { ...saved };
      this.message.set('Đã lưu.');
    });
  }

  submit() {
    this.run(this.api().submit(this.task(), this.note.trim()), (saved) => {
      this.draft = { ...saved };
      this.note = '';
      this.message.set('Đã nộp, đang chờ duyệt.');
    });
  }

  review(approve: boolean) {
    const reason = this.reason.trim();
    if (!approve && !reason) {
      this.message.set('Hãy ghi lý do trả lại.');
      return;
    }
    this.run(this.api().review(this.task(), approve, approve ? null : reason), (saved) => {
      this.draft = { ...saved };
      this.reason = '';
    });
  }

  reset() {
    this.draft = { ...this.task() };
    this.message.set('');
  }

  remove() {
    if (!confirm('Xóa công việc này?')) return;
    this.message.set('');
    this.api().remove(this.task().id).subscribe({
      next: () => {
        this.opened.emit(null);
        this.changed.emit();
      },
      error: (e) => this.message.set(e.error?.message ?? 'Không xóa được.'),
    });
  }

  copyLink() {
    const url = new URL(location.href);
    url.searchParams.set('task', this.task().id);
    navigator.clipboard.writeText(url.href).then(() => this.message.set('Đã copy link.'));
  }

  addSubtask() {
    const title = this.subtask.trim();
    if (!title) return;
    this.subtask = '';
    this.run(this.api().create(this.columns()[0].id, title, this.task().id));
  }

  toggle(sub: Task) {
    const target = this.columns().find((c) => c.isDone === !sub.completedAt);
    if (target) this.run(this.api().move(sub, target.id, null));
  }

  addComment() {
    const body = this.comment.trim();
    if (!body) return;
    this.comment = '';
    this.run(this.api().addComment(this.task().id, body));
  }

  editComment(c: Comment) {
    const body = prompt('Sửa bình luận', c.body)?.trim();
    if (body) this.run(this.api().editComment(this.task().id, c.id, body));
  }

  removeComment(c: Comment) {
    if (confirm('Xóa bình luận này?')) this.run(this.api().removeComment(this.task().id, c.id));
  }

  upload(input: HTMLInputElement) {
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    if (file.size > 10 * 1024 * 1024) {
      this.message.set('Tệp tối đa 10 MB.');
      return;
    }
    this.run(this.api().upload(this.task().id, file));
  }

  download(f: Attachment) {
    this.api().download(this.task().id, f.id).subscribe({
      next: (blob) => {
        const url = URL.createObjectURL(blob);
        Object.assign(document.createElement('a'), { href: url, download: f.fileName }).click();
        URL.revokeObjectURL(url);
      },
      error: () => this.message.set('Không tải được tệp.'),
    });
  }

  removeFile(f: Attachment) {
    if (confirm(`Xóa tệp ${f.fileName}?`)) this.run(this.api().removeFile(this.task().id, f.id));
  }
}
