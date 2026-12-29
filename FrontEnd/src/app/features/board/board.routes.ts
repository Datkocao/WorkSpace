import { Routes } from '@angular/router';
import { BoardViewComponent } from './board-view/board-view.component';

export const boardRoutes: Routes = [
  { path: 'organizations/:id/projects/:projectId', component: BoardViewComponent },
];
