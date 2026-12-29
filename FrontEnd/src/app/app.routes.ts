import { Routes } from '@angular/router';
import { authGuard, guestGuard } from './core/auth/auth.guard';
import { LoginComponent } from './features/auth/login/login.component';
import { organizationRoutes } from './features/organizations/organizations.routes';
import { projectRoutes } from './features/projects/projects.routes';
import { MainLayoutComponent } from './layout/main-layout/main-layout.component';

export const routes: Routes = [
  { path: 'login', component: LoginComponent, canActivate: [guestGuard] },
  {
    path: '',
    component: MainLayoutComponent,
    canActivate: [authGuard],
    children: [...organizationRoutes, ...projectRoutes, { path: 'invite', redirectTo: '' }],
  },
  { path: '**', redirectTo: '' },
];
