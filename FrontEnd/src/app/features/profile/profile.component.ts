import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';

@Component({
  selector: 'app-profile',
  imports: [FormsModule],
  templateUrl: './profile.component.html',
  styles: `
    :host { display: grid; gap: 2rem; max-width: 24rem; margin: 1rem auto; padding: 0 1rem; }
    form, label { display: grid; gap: .5rem; }
    img { border-radius: 50%; }
  `,
})
export class ProfileComponent {
  readonly auth = inject(AuthService);
  private router = inject(Router);

  readonly message = signal('');
  private user = this.auth.user()!;
  fullName = this.user.fullName;
  uiLanguage = this.user.uiLanguage;
  spokenLanguage = this.user.spokenLanguage;
  currentPassword = '';
  newPassword = '';
  confirm = '';

  save() {
    const { fullName, uiLanguage, spokenLanguage } = this;
    this.auth.updateProfile({ fullName, uiLanguage, spokenLanguage }).subscribe({
      next: () => this.message.set('Đã lưu hồ sơ.'),
      error: (e: HttpErrorResponse) => this.fail(e),
    });
  }

  changePassword() {
    if (this.newPassword !== this.confirm) {
      this.message.set('Hai mật khẩu mới không giống nhau.');
      return;
    }
    this.auth.changePassword(this.currentPassword, this.newPassword).subscribe({
      next: () => {
        // Máy chủ đã thu hồi mọi phiên: phải đăng nhập lại.
        this.auth.clear();
        this.router.navigateByUrl('/login');
      },
      error: (e: HttpErrorResponse) => this.fail(e),
    });
  }

  private fail(e: HttpErrorResponse) {
    this.message.set(e.error?.message ?? `Có lỗi xảy ra (mã ${e.status}).`);
  }
}
