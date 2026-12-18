import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { LibrariesService } from '@app/services/libraries.service';
import { apiErrorMessage } from '@app/shared/api';
import { BrnDialogRef } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmLabelImports } from '@spartan-ng/helm/label';

@Component({
	selector: 'kura-add-library-dialog',
	imports: [HlmButtonImports, HlmDialogImports, HlmInputImports, HlmLabelImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-6' },
	template: `
		<hlm-dialog-header>
			<h2 hlmDialogTitle>Add a library</h2>
			<p hlmDialogDescription>
				A library is a folder of images. kura indexes everything in it, and keeps its database and thumbnails in a .kura folder inside.
			</p>
		</hlm-dialog-header>
		<form class="flex flex-col gap-6" (submit)="add($event)">
			<div class="flex flex-col gap-2">
				<label hlmLabel for="library-folder">Folder</label>
				<input
					hlmInput
					id="library-folder"
					autocomplete="off"
					spellcheck="false"
					placeholder="~/Pictures"
					[value]="path()"
					[forceInvalid]="!!error()"
					[attr.aria-describedby]="error() ? 'library-folder-error' : null"
					(input)="edit($event)"
				/>
				@if (error()) {
					<p id="library-folder-error" class="text-sm text-destructive">{{ error() }}</p>
				}
			</div>
			<hlm-dialog-footer>
				<button hlmBtn variant="outline" type="button" (click)="dialog.close()">Cancel</button>
				<button hlmBtn type="submit" [disabled]="adding()">Add library</button>
			</hlm-dialog-footer>
		</form>
	`,
})
export class AddLibraryDialog {
	protected readonly dialog = inject(BrnDialogRef);
	private readonly libraries = inject(LibrariesService);
	private readonly router = inject(Router);

	protected readonly path = signal('');
	protected readonly error = signal<string | null>(null);
	protected readonly adding = signal(false);

	protected edit(event: Event): void {
		this.path.set((event.target as HTMLInputElement).value);
		this.error.set(null);
	}

	protected async add(event: Event): Promise<void> {
		event.preventDefault();
		this.adding.set(true);
		try {
			const library = await this.libraries.add(this.path());
			this.dialog.close(library);
			await this.router.navigate(['/libraries', library.id]);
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
