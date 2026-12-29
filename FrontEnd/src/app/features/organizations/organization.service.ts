import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { environment } from '../../../environments/environment';
import { Invitation, Member, Organization, Role } from '../../models/organization.model';

@Injectable({ providedIn: 'root' })
export class OrganizationService {
  private http = inject(HttpClient);
  private url = `${environment.apiUrl}/organizations`;

  list = () => this.http.get<Organization[]>(this.url);
  create = (name: string) => this.http.post<Organization>(this.url, { name });
  members = (id: string) => this.http.get<Member[]>(`${this.url}/${id}/members`);
  invitations = (id: string) => this.http.get<Invitation[]>(`${this.url}/${id}/invitations`);
  invite = (id: string, email: string, role: Role) =>
    this.http.post(`${this.url}/${id}/invitations`, { email, role });
  revoke = (id: string, invitationId: string) =>
    this.http.delete(`${this.url}/${id}/invitations/${invitationId}`);
  changeRole = (id: string, userId: string, role: Role) =>
    this.http.put(`${this.url}/${id}/members/${userId}/role`, { role });
  remove = (id: string, userId: string) => this.http.delete(`${this.url}/${id}/members/${userId}`);
  preview = (token: string) =>
    this.http.post<{ organizationName: string; role: Role }>(
      `${environment.apiUrl}/invitations/preview`, { token });
  accept = (token: string) =>
    this.http.post<Organization>(`${environment.apiUrl}/invitations/accept`, { token });
}
