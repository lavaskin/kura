import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, LOCALE_ID, resource, signal } from '@angular/core';
import { BackgroundProgress } from '@app/components/background-progress/background-progress';
import { CategoriesService } from '@app/services/categories.service';
import { LibrariesService } from '@app/services/libraries.service';
import { TidyService } from '@app/services/tidy.service';
import { apiErrorMessage } from '@app/shared/api';
import { tidyingWork } from '@app/shared/background-work';
import { count, CountPipe } from '@app/shared/count-pipe';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { injectConfirmBigChange } from '@app/pages/library/big-change-dialog';

interface TidyContext {
	libraryId: string;
}

function possessive(name: string): string {
	return name.endsWith('s') ? `${name}'` : `${name}'s`;
}

@Component({
	selector: 'kura-tidy-dialog',
	imports: [CountPipe, DatePipe, BackgroundProgress, HlmButtonImports, HlmDialogImports, HlmSkeletonImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-6' },
	templateUrl: './tidy-dialog.html',
})
export class TidyDialog {
	protected readonly dialog = inject(BrnDialogRef);
	private readonly service = inject(TidyService);
	private readonly confirm = injectConfirmBigChange();
	private readonly libraryId = injectBrnDialogContext<TidyContext>().libraryId;
	private readonly categories = inject(CategoriesService).of(this.libraryId);
	private readonly libraries = inject(LibrariesService);
	private readonly locale = inject(LOCALE_ID);

	protected readonly library = computed(() =>
		this.libraries.libraries.hasValue() ? this.libraries.libraries.value().find((library) => library.id === this.libraryId) : undefined,
	);
	protected readonly progress = computed(() => {
		const library = this.library();
		return library ? tidyingWork([library]) : null;
	});
	protected readonly summary = resource({
		params: () => {
			const library = this.library();
			return [library?.state, library?.tidying !== null, library?.tidiedAt, library?.unmovedCount].join(' ');
		},
		loader: () => this.service.summary(this.libraryId),
	});
	protected readonly failure = computed(() => (this.summary.error() ? apiErrorMessage(this.summary.error()) : ''));
	protected readonly place = computed(() => {
		if (!this.summary.hasValue()) return '';
		const [first, second] = this.summary.value().levels.map((id) => this.categories.byId().get(id)?.name ?? 'folder level');
		if (first === undefined) return '';
		const folder = `its ${possessive(first)} folder`;
		return second === undefined ? folder : `${folder}, with its ${possessive(second)} inside it`;
	});
	protected readonly moving = computed(() => {
		if (!this.summary.hasValue()) return '';
		const plan = this.summary.value().plan;
		const also = [
			...(plan.newFolders.length > 0 ? [`making ${count(plan.newFolders.length, this.locale, 'new folder')}`] : []),
			...(plan.removedFolders.length > 0 ? [`removing ${count(plan.removedFolders.length, this.locale, 'empty folder')}`] : []),
		];
		const moves = `${count(plan.files, this.locale, 'file')} ${plan.files === 1 ? 'moves' : 'move'} into ${count(plan.folders, this.locale, 'folder')}`;
		return `${[moves, also.join(' and ')].filter(Boolean).join(', ')}.`;
	});
	protected readonly busy = computed(() => this.library()?.tidying !== null || this.library()?.state !== 'ready');
	protected readonly sending = signal(false);
	protected readonly error = signal<string | null>(null);

	protected async tidy(): Promise<void> {
		await this.send(() => this.service.tidy(this.libraryId));
	}

	protected async undo(files: number): Promise<void> {
		const confirmed = await this.confirm({
			title: 'Undo the last Tidy?',
			description: `kura puts the ${count(files, this.locale, 'file')} it moved back where ${files === 1 ? 'it was' : 'they were'}, unless something else is there now, and the folders it removed back too. Keep sorted turns off until the library is tidied again.`,
			confirm: 'Undo the last Tidy',
		});
		if (confirmed) await this.send(() => this.service.undo(this.libraryId));
	}

	private async send(request: () => Promise<void>): Promise<void> {
		this.sending.set(true);
		this.error.set(null);
		try {
			await request();
			this.dialog.close();
		} catch (error) {
			this.error.set(apiErrorMessage(error));
		} finally {
			this.sending.set(false);
		}
	}
}

export function injectTidyDialog(): (libraryId: string) => void {
	const dialogs = inject(HlmDialogService);
	return (libraryId) => {
		dialogs.open<void, TidyContext>(TidyDialog, { context: { libraryId } });
	};
}
