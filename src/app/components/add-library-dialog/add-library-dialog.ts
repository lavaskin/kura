import { Component, DestroyRef, ElementRef, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { FolderImportService } from '@app/services/folder-import.service';
import { LibrariesService } from '@app/services/libraries.service';
import { apiErrorMessage } from '@app/shared/api';
import { injectDialogRequest } from '@app/shared/dialog-request';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideFolderOpen } from '@ng-icons/lucide';
import { BrnDialogRef } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { firstValueFrom } from 'rxjs';

@Component({
	selector: 'kura-add-library-dialog',
	imports: [NgIcon, HlmButtonImports, HlmDialogImports, HlmInputImports, HlmLabelImports, HlmSwitchImports],
	providers: [provideIcons({ lucideFolderOpen })],
	host: { class: 'flex flex-col gap-6' },
	templateUrl: './add-library-dialog.html',
})
export class AddLibraryDialog {
	protected readonly dialog = inject(BrnDialogRef);
	private readonly request = injectDialogRequest<string[]>();
	private readonly libraries = inject(LibrariesService);
	private readonly imports = inject(FolderImportService);
	private readonly router = inject(Router);
	private readonly destroyRef = inject(DestroyRef);
	private readonly addButton = viewChild.required<ElementRef<HTMLButtonElement>>('addButton');

	protected readonly path = signal('');
	protected readonly ratings = signal(true);
	protected readonly suggestions = signal(true);
	protected readonly error = this.request.error;
	protected readonly adding = this.request.busy;
	protected readonly choosing = signal(false);

	protected edit(event: Event): void {
		this.path.set((event.target as HTMLInputElement).value);
		this.error.set(null);
	}

	protected async choose(): Promise<void> {
		this.choosing.set(true);
		try {
			const chosen = this.libraries.chooseFolder(this.path()).pipe(takeUntilDestroyed(this.destroyRef));
			const path = await firstValueFrom(chosen, { defaultValue: null });
			if (path === null) return;
			this.path.set(path);
			this.error.set(null);
			this.addButton().nativeElement.focus();
		} catch (error) {
			this.error.set(apiErrorMessage(error));
		} finally {
			this.choosing.set(false);
		}
	}

	protected async add(event: Event): Promise<void> {
		event.preventDefault();
		const opens = await this.request.run(async () => {
			const library = await this.libraries.add(this.path(), {
				ratings: this.ratings(),
				suggestions: this.suggestions(),
			});
			const offer = await this.imports.offered(library.id).catch(() => false);
			return offer ? ['/libraries', library.id, 'import'] : ['/libraries', library.id];
		});
		if (opens) await this.router.navigate(opens);
	}
}

export function injectAddLibrary(): () => void {
	const dialogs = inject(HlmDialogService);
	return () => dialogs.open(AddLibraryDialog);
}
