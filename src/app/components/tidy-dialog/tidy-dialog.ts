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
import { injectConfirmBigChange } from '@app/components/big-change-dialog/big-change-dialog';
import { LoadError } from '@app/components/load-error/load-error';
import { TidyRename, TidySummary } from '@app/models/tidy';
import { CategoriesService } from '@app/services/categories.service';
import { LibrariesService } from '@app/services/libraries.service';
import { TagsService } from '@app/services/tags.service';
import { TidyService } from '@app/services/tidy.service';
import { apiErrorMessage } from '@app/shared/api';
import { tidyingWork } from '@app/shared/background-work';
import { count, CountPipe } from '@app/shared/count-pipe';
import { placeOf } from '@app/shared/place';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';

interface TidyContext {
	libraryId: string;
}

@Component({
	selector: 'kura-tidy-dialog',
	imports: [CountPipe, DatePipe, BackgroundProgress, LoadError, HlmButtonImports, HlmDialogImports, HlmSkeletonImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex min-w-0 flex-col gap-6' },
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
			if (library?.tidying) return 'tidying';
			return [
				library?.state,
				library?.importedAt,
				library?.levels.join(','),
				library?.fallbackCategoryId,
				library?.tidiedAt,
				library?.movedAt,
				library?.unmovedCount,
			].join(' ');
		},
		loader: () => this.service.summary(this.libraryId),
	});
	protected readonly shown = linkedSignal<TidySummary | null | undefined, TidySummary | undefined>({
		source: () => (this.summary.error() ? null : this.summary.hasValue() ? this.summary.value() : undefined),
		computation: (value, previous) => (value === null ? undefined : (value ?? previous?.value)),
	});
	protected readonly hasLevels = computed(() => (this.library()?.levels.length ?? 0) > 0);
	protected readonly place = computed(() => placeOf(this.library()?.levels ?? [], this.categories, this.library()?.fallbackCategoryId ?? null));
	protected readonly movingSummary = computed(() => {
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
	protected readonly canTidy = computed(() => !this.busy() && this.shown() !== undefined && this.hasLevels());
	protected readonly pending = signal(false);
	protected readonly error = signal<string | null>(null);

	protected retry(): void {
		this.closeButton().nativeElement.focus();
		this.summary.reload();
	}

	protected async tidy(): Promise<void> {
		if (!this.canTidy()) return;
		await this.run(async () => {
			await this.service.tidy(this.libraryId);
			this.dialog.close();
		});
	}

	protected async keep(rename: TidyRename): Promise<void> {
		if (this.pending()) return;
		this.planRegion()?.nativeElement.focus();
		await this.run(async () => {
			await this.tags.addAlias(this.libraryId, rename.tagId, rename.alias);
			this.summary.reload();
		});
	}

	protected async undo(files: number): Promise<void> {
		if (this.busy() || this.pending()) return;
		const confirmed = await this.confirm({
			title: 'Undo the last Tidy?',
			description: `kura puts the ${count(files, this.locale, 'file')} it moved back where ${files === 1 ? 'it was' : 'they were'}, unless something else is there now, and the folders it removed back too. Keep sorted turns off until the library is tidied again.`,
			confirm: 'Undo the last Tidy',
		});
		if (!confirmed) return;
		await this.run(async () => {
			await this.service.undo(this.libraryId);
			this.dialog.close();
		});
	}

	private async run(work: () => Promise<void>): Promise<void> {
		if (this.pending()) return;
		this.pending.set(true);
		this.error.set(null);
		try {
			await work();
		} catch (error) {
			this.error.set(apiErrorMessage(error));
		} finally {
			this.pending.set(false);
		}
	}
}

export function injectTidyDialog(): (libraryId: string, restoreFocus?: string | (() => void)) => void {
	const dialogs = inject(HlmDialogService);
	return (libraryId, restoreFocus) => {
		if (typeof restoreFocus === 'function') {
			dialogs.open<void, TidyContext>(TidyDialog, { context: { libraryId }, restoreFocus: false }).closed$.subscribe(restoreFocus);
		} else {
			dialogs.open<void, TidyContext>(TidyDialog, { context: { libraryId }, restoreFocus: restoreFocus ?? true });
		}
	};
}
