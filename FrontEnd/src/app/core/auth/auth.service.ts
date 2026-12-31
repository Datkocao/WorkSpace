import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { Observable, catchError, finalize, map, of, shareReplay, tap } from 'rxjs';
import { AuthResponse } from '../../models/auth.model';
import { User } from '../../models/user.model';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private http = inject(HttpClient);
  private refreshing?: Observable<boolean>;

  // Access token chỉ giữ trong bộ nhớ; tải lại trang thì lấy lại bằng cookie refresh.
  accessToken: string | null = null;
  readonly user = signal<User | null>(null);

  login(email: string, password: string) {
    return this.http
      .post<AuthResponse>('/api/v1/auth/login', { email, password })
      .pipe(tap((res) => this.setSession(res)));
  }

  googleClientId() {
    return this.http.get<{ clientId: string | null }>('/api/v1/auth/google');
  }

  googleLogin(credential: string) {
    return this.http
      .post<AuthResponse>('/api/v1/auth/google', { credential })
      .pipe(tap((res) => this.setSession(res)));
  }

  updateProfile(body: { fullName: string; uiLanguage: string; spokenLanguage: string }) {
    return this.http.put<User>('/api/v1/profile', body).pipe(tap((user) => this.user.set(user)));
  }

  changePassword(currentPassword: string, newPassword: string) {
    return this.http.put('/api/v1/profile/password', { currentPassword, newPassword });
  }

  /** Bước 1: gửi mã OTP đến email. */
  register(email: string, password: string, fullName: string) {
    return this.http.post<{ message: string }>('/api/v1/auth/register', { email, password, fullName });
  }

  /** Bước 2: đúng mã thì tài khoản được tạo và đăng nhập luôn. */
  verifyRegister(email: string, password: string, fullName: string, otp: string) {
    return this.http
      .post<AuthResponse>('/api/v1/auth/register/verify', { email, password, fullName, otp })
      .pipe(tap((res) => this.setSession(res)));
  }

  /** Mỗi lúc chỉ một lượt refresh: dùng lại token cũ sẽ thu hồi cả phiên. */
  refresh(): Observable<boolean> {
    this.refreshing ??= this.http.post<AuthResponse>('/api/v1/auth/refresh', null).pipe(
      tap((res) => this.setSession(res)),
      map(() => true),
      catchError(() => {
        this.clear();
        return of(false);
      }),
      finalize(() => (this.refreshing = undefined)),
      shareReplay(1),
    );
    return this.refreshing;
  }

  logout() {
    return this.http.post('/api/v1/auth/logout', null).pipe(finalize(() => this.clear()));
  }

  private setSession(res: AuthResponse) {
    this.accessToken = res.accessToken;
    this.user.set(res.user);
  }

  clear() {
    this.accessToken = null;
    this.user.set(null);
  }
}
