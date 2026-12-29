import { Routes } from '@angular/router';
import { OrganizationDetailComponent } from './organization-detail/organization-detail.component';
import { OrganizationListComponent } from './organization-list/organization-list.component';

export const organizationRoutes: Routes = [
  { path: '', component: OrganizationListComponent },
  { path: 'organizations/:id', component: OrganizationDetailComponent },
];
