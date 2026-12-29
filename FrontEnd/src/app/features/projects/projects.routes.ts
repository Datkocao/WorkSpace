import { Routes } from '@angular/router';
import { ProjectDetailComponent } from './project-detail/project-detail.component';

export const projectRoutes: Routes = [
  { path: 'organizations/:id/projects/:projectId/settings', component: ProjectDetailComponent },
];
