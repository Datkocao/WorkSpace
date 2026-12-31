import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { environment } from '../../../environments/environment';
import { Activity, Attachment, Column, Comment, Task } from '../../models/task.model';

@Injectable({ providedIn: 'root' })
export class TaskService {
  private http = inject(HttpClient);
  private base = (org: string, project: string) =>
    `${environment.apiUrl}/organizations/${org}/projects/${project}`;

  for(org: string, project: string) {
    const http = this.http;
    const url = this.base(org, project);
    const task = (id: string) => `${url}/tasks/${id}`;
    return {
      board: () => http.get<Column[]>(`${url}/board`),
      addColumn: (name: string) => http.post(`${url}/columns`, { name }),
      renameColumn: (id: string, name: string) => http.put(`${url}/columns/${id}`, { name }),
      reorderColumns: (columnIds: string[]) => http.put(`${url}/columns/order`, { columnIds }),
      removeColumn: (id: string, moveTo: string) =>
        http.delete(`${url}/columns/${id}${moveTo ? `?moveTo=${moveTo}` : ''}`),
      create: (columnId: string, title: string, parentTaskId: string | null = null) =>
        http.post<Task>(`${url}/tasks`, { columnId, title, parentTaskId }),
      update: (t: Task) => http.put<Task>(task(t.id), t),
      move: (t: Task, columnId: string, afterTaskId: string | null) =>
        http.put<Task>(`${task(t.id)}/move`, { columnId, afterTaskId, version: t.version }),
      submit: (t: Task, note: string) =>
        http.post<Task>(`${task(t.id)}/submit`, { note, version: t.version }),
      review: (t: Task, approve: boolean, reason: string | null = null) =>
        http.post<Task>(`${task(t.id)}/${approve ? 'approve' : 'return'}`, { reason, version: t.version }),
      remove: (id: string) => http.delete(task(id)),
      comments: (id: string) => http.get<Comment[]>(`${task(id)}/comments`),
      addComment: (id: string, body: string) => http.post(`${task(id)}/comments`, { body }),
      editComment: (id: string, commentId: string, body: string) =>
        http.put(`${task(id)}/comments/${commentId}`, { body }),
      removeComment: (id: string, commentId: string) => http.delete(`${task(id)}/comments/${commentId}`),
      activities: (id: string) => http.get<Activity[]>(`${task(id)}/activities`),
      files: (id: string) => http.get<Attachment[]>(`${task(id)}/attachments`),
      upload: (id: string, file: File) => {
        const data = new FormData();
        data.append('file', file);
        return http.post(`${task(id)}/attachments`, data);
      },
      download: (id: string, fileId: string) =>
        http.get(`${task(id)}/attachments/${fileId}`, { responseType: 'blob' }),
      removeFile: (id: string, fileId: string) => http.delete(`${task(id)}/attachments/${fileId}`),
    };
  }
}
