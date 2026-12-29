import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { environment } from '../../../environments/environment';
import { Project, ProjectMember, ProjectRole } from '../../models/project.model';

@Injectable({ providedIn: 'root' })
export class ProjectService {
  private http = inject(HttpClient);
  private url = (org: string) => `${environment.apiUrl}/organizations/${org}/projects`;

  list = (org: string) => this.http.get<Project[]>(this.url(org));
  get = (org: string, id: string) => this.http.get<Project>(`${this.url(org)}/${id}`);
  create = (org: string, body: { name: string; code: string; description: string }) =>
    this.http.post<Project>(this.url(org), body);
  update = (org: string, p: Project) => this.http.put<Project>(`${this.url(org)}/${p.id}`, p);
  members = (org: string, id: string) =>
    this.http.get<ProjectMember[]>(`${this.url(org)}/${id}/members`);
  setMember = (org: string, id: string, userId: string, role: ProjectRole) =>
    this.http.put(`${this.url(org)}/${id}/members/${userId}`, { role });
  removeMember = (org: string, id: string, userId: string) =>
    this.http.delete(`${this.url(org)}/${id}/members/${userId}`);
}
