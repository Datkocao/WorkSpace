export type Priority = 'Low' | 'Medium' | 'High' | 'Urgent';

export const PRIORITIES: Record<Priority, string> = {
  Low: 'Thấp', Medium: 'Vừa', High: 'Cao', Urgent: 'Gấp',
};

export interface Task {
  id: string;
  columnId: string;
  parentTaskId: string | null;
  title: string;
  description: string | null;
  assigneeUserId: string | null;
  reporterUserId: string;
  priority: Priority;
  dueDate: string | null;
  completedAt: string | null;
  version: number;
  reviewStatus: 'None' | 'Pending' | 'Returned' | 'Approved';
  submissionNote: string | null;
  submittedByUserId: string | null;
  submittedAt: string | null;
  returnReason: string | null;
}

export interface Column {
  id: string;
  name: string;
  isDone: boolean;
  tasks: Task[];
}

export interface Comment {
  id: string;
  authorUserId: string;
  authorName: string;
  body: string;
  createdAt: string;
  editedAt: string | null;
}

export interface Activity {
  id: string;
  actorName: string;
  action: string;
  createdAt: string;
}

export interface Attachment {
  id: string;
  fileName: string;
  sizeBytes: number;
  uploadedByUserId: string;
}
