import { HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, switchMap, throwError } from 'rxjs';
import { AuthService } from '../auth/auth.service';

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  // Các API này không cần access token và không được tự refresh.
  if (/\/api\/v1\/auth\/(login|register|refresh|logout|forgot-password|reset-password)$/.test(req.url)) {
    return next(req);
  }

  const withToken = (r: HttpRequest<unknown>) =>
    auth.accessToken ? r.clone({ setHeaders: { Authorization: `Bearer ${auth.accessToken}` } }) : r;
  const sentToken = auth.accessToken;

  return next(withToken(req)).pipe(
    catchError((error: HttpErrorResponse) => {
      if (error.status !== 401) return throwError(() => error);
      // Request khác đã refresh xong trong lúc chờ thì chỉ cần gửi lại.
      if (auth.accessToken && auth.accessToken !== sentToken) return next(withToken(req));
      return auth.refresh().pipe(
        switchMap((ok) => {
          if (ok) return next(withToken(req));
          router.navigateByUrl('/login');
          return throwError(() => error);
        }),
      );
    }),
  );
};
