import { HttpErrorResponse } from '@angular/common/http';
import { apiErrorMessage } from './api';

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
