import { DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { SessionService } from '@app/services/session.service';
import { apiErrorMessage } from '@app/shared/api';
import { afterSignIn } from '@app/shared/sign-in';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmLabelImports } from '@spartan-ng/helm/label';

@Component({
	selector: 'kura-sign-in-page',
	imports: [HlmButtonImports, HlmInputImports, HlmLabelImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 items-center justify-center p-6' },
	templateUrl: './sign-in.page.html',
})
export class SignInPage {
	readonly then = input<string>();

	private readonly session = inject(SessionService);
	private readonly location = inject(DOCUMENT).location;

	protected readonly password = signal('');
	protected readonly error = signal<string | null>(null);
	protected readonly signingIn = signal(false);

	protected edit(event: Event): void {
		this.password.set((event.target as HTMLInputElement).value);
		this.error.set(null);
	}

	protected async signIn(event: Event): Promise<void> {
		event.preventDefault();
		this.signingIn.set(true);
		try {
			await this.session.signIn(this.password());
			this.location.assign(afterSignIn(this.then()));
		} catch (error) {
			this.error.set(apiErrorMessage(error));
			this.signingIn.set(false);
		}
	}
}
