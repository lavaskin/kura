import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { apiErrorMessage, attempt, saveChoice } from './api';

describe('apiErrorMessage', () => {
	it("shows the API's own message as it is", () => {
		const error = new HttpErrorResponse({ status: 400, error: { error: "Couldn't add the library: choose a folder." } });

		expect(apiErrorMessage(error)).toBe("Couldn't add the library: choose a folder.");
	});

	it("says kura can't be reached when the request never got an answer", () => {
		const unreachable = apiErrorMessage(new HttpErrorResponse({ status: 0, error: new ProgressEvent('error') }));

		expect(unreachable).not.toBe(apiErrorMessage(new HttpErrorResponse({ status: 502, error: '<html>' })));
	});

	it('falls back to a message of its own for anything that has no body to read', () => {
		expect(apiErrorMessage(new Error('boom'))).toBe(apiErrorMessage(new HttpErrorResponse({ status: 500 })));
	});
});

describe('attempt', () => {
	const refusal = new HttpErrorResponse({ status: 400, error: { error: "Couldn't do that." } });

	it('is busy with the last error cleared while the task runs, and neither once it works', async () => {
		const busy = signal(false);
		const error = signal<string | null>('Before.');
		let during: unknown;

		const worked = await attempt({ busy, error }, async () => {
			during = [busy(), error()];
		});

		expect(during).toEqual([true, null]);
		expect([worked, busy(), error()]).toEqual([true, false, null]);
	});

	it('says why the task failed and stops being busy', async () => {
		const busy = signal(false);
		const error = signal<string | null>(null);

		const worked = await attempt({ busy, error }, () => Promise.reject(refusal));

		expect([worked, busy(), error()]).toEqual([false, false, "Couldn't do that."]);
	});

	it('leaves the state of the page open now alone when the task ends after its own was left', async () => {
		const busy = signal(false);
		const error = signal<string | null>(null);
		let here = true;

		const worked = await attempt({ busy, error, here: () => here }, async () => {
			here = false;
			busy.set(true);
			error.set('From the page open now.');
			throw refusal;
		});

		expect([worked, busy(), error()]).toEqual([false, true, 'From the page open now.']);
	});
});

describe('saveChoice', () => {
	it('shows the choice at once, and keeps it when it saves or puts back what was saved when it fails', async () => {
		const field = signal('old');
		const error = signal<string | null>(null);
		const during: string[] = [];
		const choose = (value: string, save: () => Promise<void>): Promise<void> =>
			saveChoice({ field, saved: () => 'old', error }, value, () => {
				during.push(field());
				return save();
			});

		await choose('refused', () => Promise.reject(new HttpErrorResponse({ status: 400, error: { error: "Couldn't do that." } })));
		expect([field(), error()]).toEqual(['old', "Couldn't do that."]);

		await choose('new', () => Promise.resolve());
		expect([field(), error()]).toEqual(['new', null]);
		expect(during).toEqual(['refused', 'new']);
	});
});
