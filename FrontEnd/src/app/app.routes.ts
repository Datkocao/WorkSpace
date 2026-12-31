import { Routes } from '@angular/router';
import { authGuard, guestGuard } from './core/auth/auth.guard';
import { ForgotPasswordComponent } from './features/auth/forgot-password/forgot-password.component';
import { LoginComponent } from './features/auth/login/login.component';
import { ProfileComponent } from './features/profile/profile.component';
import { organizationRoutes } from './features/organizations/organizations.routes';
import { boardRoutes } from './features/board/board.routes';
import { projectRoutes } from './features/projects/projects.routes';
import { MainLayoutComponent } from './layout/main-layout/main-layout.component';

export const routes: Routes = [
  { path: 'login', component: LoginComponent, canActivate: [guestGuard] },
  { path: 'forgot-password', component: ForgotPasswordComponent, canActivate: [guestGuard] },
  {
    path: '',
    component: MainLayoutComponent,
    canActivate: [authGuard],
    children: [{ path: 'profile', component: ProfileComponent }, ...organizationRoutes, ...projectRoutes, ...boardRoutes, { path: 'invite', redirectTo: '' }],
  },
  { path: '**', redirectTo: '' },
];
