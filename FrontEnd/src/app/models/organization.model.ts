export type Role = 'Owner' | 'Admin' | 'Member';

export interface Organization {
  id: string;
  name: string;
  slug: string;
  myRole: Role;
}

export interface Member {
  userId: string;
  email: string;
  fullName: string;
  role: Role;
}

export interface Invitation {
  id: string;
  email: string;
  role: Role;
  expiresAt: string;
}
