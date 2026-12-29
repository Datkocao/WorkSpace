export type ProjectStatus = 'Active' | 'Archived';
export type ProjectRole = 'Manager' | 'Member';

export interface Project {
  id: string;
  name: string;
  code: string;
  description: string | null;
  status: ProjectStatus;
}

export interface ProjectMember {
  userId: string;
  email: string;
  fullName: string;
  role: ProjectRole;
}
