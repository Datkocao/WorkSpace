import { HttpErrorResponse } from '@angular/common/http';
import { Component, ElementRef, afterNextRender, inject, signal, viewChild } from '@angular/core';
import { FormBuilder, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { switchMap } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { renderGoogleButton } from './google-button';

@Component({
  selector: 'app-login',
  imports: [ReactiveFormsModule, FormsModule, RouterLink],
  templateUrl: './login.component.html',
  styleUrl: './login.component.css',
})
export class LoginComponent {
  private auth = inject(AuthService);
  private router = inject(Router);

  readonly form = inject(FormBuilder).nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', Validators.required],
  });
  private returnUrl = inject(ActivatedRoute).snapshot.queryParamMap.get('returnUrl') || '/';

  readonly registering = signal(false);
  fullName = '';
  readonly loading = signal(false);
  readonly error = signal('');

  private googleBox = viewChild.required<ElementRef<HTMLElement>>('google');

  constructor() {
    afterNextRender(() =>
      this.auth.googleClientId().subscribe(({ clientId }) => {
        if (clientId) renderGoogleButton(this.googleBox().nativeElement, clientId, (c) => this.google(c));
      }),
    );
  }

  private google(credential: string) {
    this.error.set('');
    this.auth.googleLogin(credential).subscribe({
      next: () => this.router.navigateByUrl(this.returnUrl),
      error: (e: HttpErrorResponse) =>
        this.error.set(e.error?.message ?? `Không đăng nhập được bằng Google (mã ${e.status}).`),
    });
  }

  submit() {
    if (this.form.invalid || this.loading()) return;
    this.loading.set(true);
    this.error.set('');
    const { email, password } = this.form.getRawValue();

    const login = this.auth.login(email, password);
    const request = this.registering()
      ? this.auth.register(email, password, this.fullName.trim()).pipe(switchMap(() => login))
      : login;

    request.subscribe({
      next: () => this.router.navigateByUrl(this.returnUrl),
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
