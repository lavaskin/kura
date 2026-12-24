import { DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, ElementRef, inject, signal, viewChild } from '@angular/core';
import { RouterLink, RouterOutlet } from '@angular/router';
import { BackgroundFailure } from '@app/components/background-failure/background-failure';
import { BackgroundProgress } from '@app/components/background-progress/background-progress';
import { LibrarySwitcher } from '@app/components/library-switcher/library-switcher';
import { LoadError } from '@app/components/load-error/load-error';
import { LibrariesService } from '@app/services/libraries.service';
import { SessionService } from '@app/services/session.service';
import { StatusService } from '@app/services/status.service';
import { RemovalFocus } from '@app/shared/removal-focus';
import { PhoneWidth } from '@app/shared/phone-width';
import { SafeMode } from '@app/shared/safe-mode';
import { apiErrorMessage } from '@app/shared/api';
import { SIGN_IN_PATH } from '@app/shared/sign-in';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideLogOut } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';

@Component({
	selector: 'kura-root',
	imports: [
		RouterOutlet,
		RouterLink,
		BackgroundFailure,
		BackgroundProgress,
		LibrarySwitcher,
		LoadError,
		NgIcon,
		RemovalFocus,
		HlmButtonImports,
		HlmLabelImports,
		HlmSkeletonImports,
		HlmSwitchImports,
	],
	providers: [provideIcons({ lucideLogOut })],
	templateUrl: './app.html',
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex h-dvh flex-col' },
})
export class App {
	protected readonly status = inject(StatusService).status;
	protected readonly indexing = inject(LibrariesService).indexing;
	protected readonly lookingUp = inject(LibrariesService).lookingUp;
	protected readonly importing = inject(LibrariesService).importing;
	protected readonly tidying = inject(LibrariesService).tidying;
	protected readonly failures = inject(LibrariesService).failures;
	protected readonly several = inject(LibrariesService).several;
	protected readonly safeMode = inject(SafeMode);
	protected readonly phone = inject(PhoneWidth).phone;
	private readonly session = inject(SessionService);
	protected readonly thisPc = this.session.thisPc;
	protected readonly signedIn = this.session.signedIn;
	protected readonly sessionError = this.session.loadError;
	protected readonly signOutError = signal<string | null>(null);
	protected readonly location = inject(DOCUMENT).location;

	private readonly safeModeLabel = viewChild.required<ElementRef<HTMLElement>>('safeModeLabel');
	protected readonly safeModeSwitch = { focus: () => this.safeModeLabel().nativeElement.querySelector<HTMLElement>('[role=switch]')?.focus() };

	protected async signOut(): Promise<void> {
		this.signOutError.set(null);
		try {
			await this.session.signOut();
			this.location.assign(SIGN_IN_PATH);
		} catch (error) {
			this.signOutError.set(apiErrorMessage(error));
		}
	}
}
