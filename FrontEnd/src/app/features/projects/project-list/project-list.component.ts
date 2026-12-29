import { Component, OnInit, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Project } from '../../../models/project.model';
import { ProjectService } from '../project.service';

@Component({
  selector: 'app-project-list',
  imports: [FormsModule, RouterLink],
  templateUrl: './project-list.component.html',
})
export class ProjectListComponent implements OnInit {
  private api = inject(ProjectService);
  readonly organizationId = input.required<string>();
  readonly canCreate = input(false);

  readonly items = signal<Project[] | null>(null);
  readonly error = signal('');
  form = { name: '', code: '', description: '' };

  ngOnInit() {
    this.load();
  }

  load() {
    this.api.list(this.organizationId()).subscribe({
      next: (x) => this.items.set(x),
      error: (e) => this.error.set(e.error?.message ?? 'Không tải được dự án.'),
    });
  }

  create() {
    this.error.set('');
    this.api.create(this.organizationId(), this.form).subscribe({
      next: () => {
        this.form = { name: '', code: '', description: '' };
        this.load();
      },
      error: (e) => this.error.set(e.error?.message ?? 'Không tạo được dự án.'),
    });
  }
}
