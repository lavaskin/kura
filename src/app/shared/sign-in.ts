import { DOCUMENT } from '@angular/common';
import { HttpErrorResponse, HttpInterceptorFn, HttpStatusCode } from '@angular/common/http';
import { inject } from '@angular/core';
import { CanActivateFn, CanMatchFn, Router } from '@angular/router';
import { SessionService } from '@app/services/session.service';
import { catchError, throwError } from 'rxjs';
import { API } from './api';

export const SIGN_IN_PATH = '/sign-in';

export const signInInterceptor: HttpInterceptorFn = (request, next) => {
	const location = inject(DOCUMENT).location;
	return next(request).pipe(
		catchError((error: unknown) => {
			if (
				error instanceof HttpErrorResponse &&
				error.status === HttpStatusCode.Unauthorized &&
				!request.url.startsWith(`${API}/session`) &&
				location.pathname !== SIGN_IN_PATH
			) {
				location.assign(`${SIGN_IN_PATH}?then=${encodeURIComponent(location.pathname + location.search)}`);
			}
			return throwError(() => error);
		}),
	);
};

export const onThisPc: CanMatchFn = () => inject(SessionService).thisPc();

export const onOtherDevice: CanActivateFn = () => !inject(SessionService).thisPc() || inject(Router).parseUrl('/');

const SAME_SITE = 'http://kura.invalid';

export function afterSignIn(then: string | undefined): string {
	if (!then?.startsWith('/')) return '/';
	const url = new URL(then, SAME_SITE);
	return url.origin === SAME_SITE && url.pathname !== SIGN_IN_PATH ? url.pathname + url.search : '/';
}
