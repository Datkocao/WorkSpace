import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { map } from 'rxjs';
import { AuthService } from './auth.service';

export const authGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  const login = inject(Router).createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
  return auth.user() ? true : auth.refresh().pipe(map((ok) => ok || login));
};

export const guestGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const home = inject(Router).parseUrl('/');
  return auth.user() ? home : auth.refresh().pipe(map((ok) => (ok ? home : true)));
};
