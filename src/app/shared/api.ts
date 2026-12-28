import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { WritableSignal } from '@angular/core';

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

export async function unlessNotFound<T>(request: Promise<T>): Promise<T | undefined> {
	try {
		return await request;
	} catch (error) {
		if (isNotFound(error)) return undefined;
		throw error;
	}
}

export interface Attempt {
	busy?: WritableSignal<boolean>;
	error: WritableSignal<string | null>;
	here?: () => boolean;
}

export async function attempt({ busy, error, here = () => true }: Attempt, task: () => Promise<unknown>): Promise<boolean> {
	busy?.set(true);
	error.set(null);
	try {
		await task();
		return true;
	} catch (caught) {
		if (here()) error.set(apiErrorMessage(caught));
		return false;
	} finally {
		if (here()) busy?.set(false);
	}
}

export interface Choice<T> {
	field: WritableSignal<T>;
	saved: () => T;
	error: WritableSignal<string | null>;
}

export async function saveChoice<T>({ field, saved, error }: Choice<T>, value: T, save: () => Promise<unknown>): Promise<void> {
	field.set(value);
	if (!(await attempt({ error }, save))) field.set(saved());
}
