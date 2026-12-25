import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';

export const API = '/api';

export function libraryUrl(libraryId: string): string {
	return `${API}/libraries/${encodeURIComponent(libraryId)}`;
}

const UNREACHABLE = "Couldn't reach kura. Check that it's still running.";
const UNEXPECTED = "Couldn't do that: something went wrong in kura.";

export function apiErrorMessage(error: unknown): string {
	if (!(error instanceof HttpErrorResponse)) return UNEXPECTED;
	const body: unknown = error.error;
	if (typeof body === 'object' && body !== null && 'error' in body && typeof body.error === 'string') {
		return body.error;
	}
	return error.status === 0 ? UNREACHABLE : UNEXPECTED;
}

export function isConflict(error: unknown): boolean {
	return error instanceof HttpErrorResponse && error.status === HttpStatusCode.Conflict;
}

export function isNotFound(error: unknown): boolean {
	return error instanceof HttpErrorResponse && error.status === HttpStatusCode.NotFound;
}
