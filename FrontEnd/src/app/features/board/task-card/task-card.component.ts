import { Component, computed, input } from '@angular/core';
import { PRIORITIES, Task } from '../../../models/task.model';

@Component({
  selector: 'app-task-card',
  template: `
    <strong>{{ task().title }}</strong>
    <small>
      <span>{{ priorities[task().priority] }}</span>
      @if (task().reviewStatus === 'Pending') { <span class="soon">Chờ duyệt</span> }
      @if (task().reviewStatus === 'Returned') { <span class="late">Bị trả lại</span> }
      @if (assignee()) { <span>{{ assignee() }}</span> }
      @if (task().dueDate; as due) { <span [class]="dueClass()">Hạn {{ due }}</span> }
      @if (total()) { <span>Việc con {{ done() }}/{{ total() }}</span> }
    </small>
  `,
  styles: `
    :host { display: grid; gap: .35rem; background: var(--surface); padding: .7rem; border-radius: 8px;
      box-shadow: 0 1px 3px #0002; cursor: pointer; }
    small { display: flex; flex-wrap: wrap; gap: .5rem; }
    .late { color: var(--danger); font-weight: 600; }
    .soon { background: var(--warn-bg); }
  `,
})
export class TaskCardComponent {
  readonly task = input.required<Task>();
  readonly assignee = input('');
  readonly done = input(0);
  readonly total = input(0);
  readonly priorities = PRIORITIES;

  readonly dueClass = computed(() => {
    const { dueDate, completedAt } = this.task();
    if (!dueDate || completedAt) return '';
    const today = new Date().setHours(0, 0, 0, 0);
    const days = Math.round((new Date(`${dueDate}T00:00`).getTime() - today) / 86_400_000);
    return days < 0 ? 'late' : days <= 2 ? 'soon' : '';
  });
}
