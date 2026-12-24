import { DOCUMENT } from '@angular/common';
import { HttpErrorResponse, HttpInterceptorFn, HttpStatusCode } from '@angular/common/http';
import { inject } from '@angular/core';
import { CanActivateFn, CanMatchFn, Router } from '@angular/router';
import { SessionService } from '@app/services/session.service';
import { catchError, throwError } from 'rxjs';
import { API } from './api';

export const SIGN_IN_PATH = '/sign-in';

export const signInInterceptor: HttpInterceptorFn = (request, next) => {
	const router = inject(Router);
	const location = inject(DOCUMENT).location;
	return next(request).pipe(
		catchError((error: unknown) => {
			if (
				error instanceof HttpErrorResponse &&
				error.status === HttpStatusCode.Unauthorized &&
				!request.url.startsWith(`${API}/session`) &&
				location.pathname !== SIGN_IN_PATH
			) {
				void router.navigate([SIGN_IN_PATH], { queryParams: { then: location.pathname + location.search } });
			}
			return throwError(() => error);
		}),
	);
};

export const onThisPc: CanMatchFn = () => inject(SessionService).thisPc();

export const onOtherDevice: CanActivateFn = () => !inject(SessionService).thisPc() || inject(Router).parseUrl('/');

export function afterSignIn(then: string | undefined): string {
	return then?.startsWith('/') && !then.startsWith('//') && then !== SIGN_IN_PATH ? then : '/';
}
