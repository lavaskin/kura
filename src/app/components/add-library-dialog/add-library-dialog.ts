import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { FolderImportService } from '@app/services/folder-import.service';
import { LibrariesService } from '@app/services/libraries.service';
import { apiErrorMessage } from '@app/shared/api';
import { IMPORT_OFFERED } from '@app/shared/import-offered';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideFolderOpen } from '@ng-icons/lucide';
import { BrnDialogRef } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { firstValueFrom } from 'rxjs';

@Component({
	selector: 'kura-add-library-dialog',
	imports: [NgIcon, HlmButtonImports, HlmDialogImports, HlmInputImports, HlmLabelImports],
	providers: [provideIcons({ lucideFolderOpen })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-6' },
	templateUrl: './add-library-dialog.html',
})
export class AddLibraryDialog {
	protected readonly dialog = inject(BrnDialogRef);
	private readonly libraries = inject(LibrariesService);
	private readonly imports = inject(FolderImportService);
	private readonly router = inject(Router);
	private readonly destroyRef = inject(DestroyRef);
	private readonly addButton = viewChild.required<ElementRef<HTMLButtonElement>>('addButton');

	protected readonly path = signal('');
	protected readonly error = signal<string | null>(null);
	protected readonly adding = signal(false);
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
		this.adding.set(true);
		try {
			const library = await this.libraries.add(this.path());
			const offer = await this.imports.offered(library.id).catch(() => false);
			this.dialog.close(library);
			if (offer) await this.router.navigate(['/libraries', library.id, 'import'], { state: IMPORT_OFFERED });
			else await this.router.navigate(['/libraries', library.id]);
		} catch (error) {
			this.error.set(apiErrorMessage(error));
		} finally {
			this.adding.set(false);
		}
	}
}

export function injectAddLibrary(): () => void {
	const dialogs = inject(HlmDialogService);
	return () => dialogs.open(AddLibraryDialog);
}
