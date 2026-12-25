import { ChangeDetectionStrategy, Component, ElementRef, inject, signal, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import { injectAddLibrary } from '@app/components/add-library-dialog/add-library-dialog';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { LoadError } from '@app/components/load-error/load-error';
import { injectOtherDevices } from '@app/components/other-devices-dialog/other-devices-dialog';
import { Library } from '@app/models/library';
import { LibrariesService } from '@app/services/libraries.service';
import { SessionService } from '@app/services/session.service';
import { PhoneWidth } from '@app/shared/phone-width';
import { RemovalFocus, RemovalFocusImports } from '@app/shared/removal-focus';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideFolderPlus, lucideImages, lucideSmartphone } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { LibrarySummary } from './library-summary';
import { injectRemoveLibrary } from './remove-library-dialog';

@Component({
	selector: 'kura-libraries-page',
	imports: [RouterLink, NgIcon, EmptyState, LibrarySummary, LoadError, RemovalFocusImports, HlmButtonImports, HlmSkeletonImports],
	providers: [provideIcons({ lucideFolderPlus, lucideImages, lucideSmartphone })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 flex-col' },
	templateUrl: './libraries.page.html',
})
export class LibrariesPage {
	protected readonly libraries = inject(LibrariesService).libraries;
	protected readonly add = injectAddLibrary();
	protected readonly openOtherDevices = injectOtherDevices();
	protected readonly thisPc = inject(SessionService).thisPc;
	protected readonly buttonSize = inject(PhoneWidth).buttonSize;
	private readonly confirmRemove = injectRemoveLibrary();
	private readonly listRemovals = viewChild('list', { read: RemovalFocus });
	private readonly addButton = viewChild<ElementRef<HTMLButtonElement>>('addButton');
	private readonly emptyAdd = viewChild<ElementRef<HTMLButtonElement>>('emptyAdd');
	protected readonly addFallback = { focus: () => (this.emptyAdd() ?? this.addButton())?.nativeElement.focus() };
	protected readonly removeError = signal<string | null>(null);

	protected async remove(library: Library, button: HTMLButtonElement): Promise<void> {
		this.removeError.set(null);
		const removals = this.listRemovals();
		const refocus = removals?.refocusFrom(button);
		const result = await this.confirmRemove(library);
		if (result) this.removeError.set(result.error);
		if (removals && refocus && removals.focusLost()) refocus();
	}
}
