export interface User {
  id: string;
  email: string;
  fullName: string;
  uiLanguage: string;
  spokenLanguage: string;
  avatarUrl: string | null;
  hasPassword: boolean;
}
