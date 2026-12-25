import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { SessionService } from '@app/services/session.service';
import { apiErrorMessage } from '@app/shared/api';
import { BrnDialogRef } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmLabelImports } from '@spartan-ng/helm/label';

@Component({
	selector: 'kura-other-devices-dialog',
	imports: [HlmButtonImports, HlmDialogImports, HlmInputImports, HlmLabelImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-6' },
	templateUrl: './other-devices-dialog.html',
})
export class OtherDevicesDialog {
	protected readonly dialog = inject(BrnDialogRef);
	private readonly sessions = inject(SessionService);

	protected readonly session = this.sessions.session;
	protected readonly password = signal('');
	protected readonly again = signal('');
	protected readonly error = signal<string | null>(null);
	protected readonly done = signal<string | null>(null);
	protected readonly busy = signal(false);

	constructor() {
		void this.sessions.load();
	}

	protected edit(field: 'password' | 'again', event: Event): void {
		this[field].set((event.target as HTMLInputElement).value);
		this.error.set(null);
		this.done.set(null);
	}

	protected async setPassword(event: Event): Promise<void> {
		event.preventDefault();
		if (this.password() !== this.again()) {
			this.error.set("Couldn't set the password: the two don't match.");
			return;
		}
		const changing = this.session()?.passwordSet === true;
		await this.act(async () => {
			await this.sessions.setPassword(this.password());
			this.password.set('');
			this.again.set('');
			return changing ? 'Password changed. Every other device is signed out.' : 'Password set. Other devices sign in with it.';
		});
	}

	protected signOutEverywhere(): Promise<void> {
		return this.act(async () => {
			await this.sessions.signOutEverywhere();
			return 'Every other device is signed out.';
		});
	}

	protected removePassword(): Promise<void> {
		return this.act(async () => {
			await this.sessions.removePassword();
			return "Password removed. Other devices can't sign in until one is set.";
		});
	}

	private async act(action: () => Promise<string>): Promise<void> {
		this.busy.set(true);
		this.error.set(null);
		this.done.set(null);
		try {
			this.done.set(await action());
		} catch (error) {
			this.error.set(apiErrorMessage(error));
		} finally {
			this.busy.set(false);
		}
	}
}

export function injectOtherDevices(): () => void {
	const dialogs = inject(HlmDialogService);
	return () => dialogs.open(OtherDevicesDialog);
}
