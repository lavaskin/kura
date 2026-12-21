import { DatePipe } from '@angular/common';
import {
	ChangeDetectionStrategy,
	Component,
	computed,
	ElementRef,
	inject,
	linkedSignal,
	LOCALE_ID,
	resource,
	signal,
	viewChild,
} from '@angular/core';
import { BackgroundProgress } from '@app/components/background-progress/background-progress';
import { LoadError } from '@app/components/load-error/load-error';
import { TidyRename, TidySummary } from '@app/models/tidy';
import { injectConfirmBigChange } from '@app/pages/library/big-change-dialog';
import { CategoriesService } from '@app/services/categories.service';
import { LibrariesService } from '@app/services/libraries.service';
import { TagsService } from '@app/services/tags.service';
import { TidyService } from '@app/services/tidy.service';
import { apiErrorMessage } from '@app/shared/api';
import { tidyingWork } from '@app/shared/background-work';
import { count, CountPipe } from '@app/shared/count-pipe';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { placeOf } from './place';

interface TidyContext {
	libraryId: string;
}

@Component({
	selector: 'kura-tidy-dialog',
	imports: [CountPipe, DatePipe, BackgroundProgress, LoadError, HlmButtonImports, HlmDialogImports, HlmSkeletonImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-6' },
	templateUrl: './tidy-dialog.html',
})
export class TidyDialog {
	protected readonly dialog = inject(BrnDialogRef);
	private readonly service = inject(TidyService);
	private readonly tags = inject(TagsService);
	private readonly confirm = injectConfirmBigChange();
	private readonly libraryId = injectBrnDialogContext<TidyContext>().libraryId;
	private readonly categories = inject(CategoriesService).of(this.libraryId);
	private readonly libraries = inject(LibrariesService);
	private readonly locale = inject(LOCALE_ID);
	private readonly closeButton = viewChild.required<ElementRef<HTMLButtonElement>>('close');
	private readonly planRegion = viewChild<ElementRef<HTMLElement>>('planRegion');

	protected readonly placeholderLists = [0, 1];
	protected readonly placeholderRows = [0, 1, 2, 3, 4];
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
			return [library?.state, library?.tidying !== null, library?.tidiedAt, library?.unmovedCount, library?.importedAt].join(' ');
		},
		loader: () => this.service.summary(this.libraryId),
	});
	protected readonly shown = linkedSignal<TidySummary | undefined, TidySummary | undefined>({
		source: () => (this.summary.hasValue() ? this.summary.value() : undefined),
		computation: (value, previous) => value ?? previous?.value,
	});
	protected readonly imported = computed(() => !!this.library()?.importedAt);
	protected readonly levelled = computed(() => (this.library()?.levels.length ?? 0) > 0);
	protected readonly place = computed(() => {
		const place = placeOf(this.library()?.levels ?? [], this.categories);
		return place === null ? 'its place' : `its place: ${place}`;
	});
	protected readonly moving = computed(() => {
		const plan = this.shown()?.plan;
		if (!plan) return '';
		const also = [
			...(plan.newFolders.length > 0 ? [`making ${count(plan.newFolders.length, this.locale, 'new folder')}`] : []),
			...(plan.removedFolders.length > 0 ? [`removing ${count(plan.removedFolders.length, this.locale, 'empty folder')}`] : []),
		];
		const moves = `${count(plan.files, this.locale, 'file')} ${plan.files === 1 ? 'moves' : 'move'} into ${count(plan.folders, this.locale, 'folder')}`;
		return `${[moves, also.join(' and ')].filter(Boolean).join(', ')}.`;
	});
	protected readonly busy = computed(() => {
		const library = this.library();
		return library?.state !== 'ready' || library.tidying !== null || library.importing !== null;
	});
	protected readonly canTidy = computed(() => !this.busy() && this.shown() !== undefined && this.imported() && this.levelled());
	protected readonly sending = signal(false);
	protected readonly keeping = signal(false);
	protected readonly error = signal<string | null>(null);

	protected retry(): void {
		this.closeButton().nativeElement.focus();
		this.summary.reload();
	}

	protected async tidy(): Promise<void> {
		if (!this.canTidy()) return;
		await this.send(() => this.service.tidy(this.libraryId));
	}

	protected async keep(rename: TidyRename): Promise<void> {
		if (this.keeping() || this.sending()) return;
		this.keeping.set(true);
		this.error.set(null);
		this.planRegion()?.nativeElement.focus();
		try {
			await this.tags.addAlias(this.libraryId, rename.tagId, rename.alias);
			this.summary.reload();
		} catch (error) {
			this.error.set(apiErrorMessage(error));
		} finally {
			this.keeping.set(false);
		}
	}

	protected async undo(files: number): Promise<void> {
		if (this.busy() || this.sending()) return;
		const confirmed = await this.confirm({
			title: 'Undo the last Tidy?',
			description: `kura puts the ${count(files, this.locale, 'file')} it moved back where ${files === 1 ? 'it was' : 'they were'}, unless something else is there now, and the folders it removed back too. Keep sorted turns off until the library is tidied again.`,
			confirm: 'Undo the last Tidy',
		});
		if (confirmed) await this.send(() => this.service.undo(this.libraryId));
	}

	private async send(request: () => Promise<void>): Promise<void> {
		if (this.sending()) return;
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

export function injectTidyDialog(): (libraryId: string, restoreFocus?: string) => void {
	const dialogs = inject(HlmDialogService);
	return (libraryId, restoreFocus) => {
		dialogs.open<void, TidyContext>(TidyDialog, { context: { libraryId }, restoreFocus: restoreFocus ?? true });
	};
}
