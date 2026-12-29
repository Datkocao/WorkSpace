import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { environment } from '../../../../environments/environment';

@Component({
  selector: 'app-forgot-password',
  imports: [FormsModule, RouterLink],
  templateUrl: './forgot-password.component.html',
  styleUrl: '../login/login.component.css',
})
export class ForgotPasswordComponent {
  private http = inject(HttpClient);
  private router = inject(Router);
  private url = `${environment.apiUrl}/auth`;

  readonly sent = signal(false);
  readonly done = signal(false);
  readonly loading = signal(false);
  readonly message = signal('');
  readonly error = signal('');
  email = '';
  otp = '';
  password = '';
  confirm = '';

  sendCode() {
    this.run(this.http.post<{ message: string }>(`${this.url}/forgot-password`, { email: this.email.trim() }),
      (res) => {
        this.sent.set(true);
        this.message.set(res.message);
      });
  }

  reset() {
    if (this.password !== this.confirm) {
      this.error.set('Hai mật khẩu không giống nhau.');
      return;
    }
    const body = { email: this.email.trim(), otp: this.otp.trim(), newPassword: this.password };
    this.run(this.http.post(`${this.url}/reset-password`, body), () => this.done.set(true));
  }

  toLogin() {
    this.router.navigateByUrl('/login');
  }

  private run<T>(request: Observable<T>, ok: (value: T) => void) {
    this.loading.set(true);
    this.error.set('');
    this.message.set('');
    request.subscribe({
      next: (value) => {
        this.loading.set(false);
        ok(value);
      },
      error: (e: HttpErrorResponse) => {
        this.loading.set(false);
        this.error.set(
          e.status === 429
            ? 'Bạn thử quá nhiều lần. Hãy đợi một phút.'
            : (e.error?.message ?? `Không kết nối được máy chủ (mã ${e.status}).`),
        );
      },
    });
  }
}
