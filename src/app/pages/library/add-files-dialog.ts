import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, ElementRef, inject, LOCALE_ID, signal, untracked, viewChild } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { BackgroundProgress } from '@app/components/background-progress/background-progress';
import { RemovableChip } from '@app/components/removable-chip/removable-chip';
import { LeftOutTag, TagField } from '@app/components/tag-field/tag-field';
import { TypedTagName } from '@app/components/typed-tag-name/typed-tag-name';
import { AddedFile, Addition } from '@app/models/addition';
import { TypedTag } from '@app/models/tag';
import { AdditionsService } from '@app/services/additions.service';
import { CategoriesService } from '@app/services/categories.service';
import { LibrariesService } from '@app/services/libraries.service';
import { TagsService } from '@app/services/tags.service';
import { isAddable, WHAT_KURA_READS } from '@app/shared/addable-files';
import { apiErrorMessage } from '@app/shared/api';
import { CLOSE_GOES_BACK } from '@app/shared/back-to-grid';
import { BackgroundWork } from '@app/shared/background-work';
import { BytesPipe } from '@app/shared/bytes-pipe';
import { count, CountPipe } from '@app/shared/count-pipe';
import { injectRefocusIfLost } from '@app/shared/focus-lost';
import { RemovalFocus } from '@app/shared/removal-focus';
import { quoted } from '@app/shared/search';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideHistory } from '@ng-icons/lucide';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { catchError, from, map, mergeMap, of, Subscription } from 'rxjs';
import { SummaryGroup } from './summary-group';

const AT_ONCE = 3;
const TAG_FIELD_ID = 'add-files-tag';

export interface AddFilesContext {
	libraryId: string;
	files: File[];
	folders: number;
}

interface ChosenTag {
	typed: string;
	tag: TypedTag;
}

interface FileResult {
	name: string;
	added?: AddedFile;
	error?: string;
	errorNamesFile?: boolean;
}

type Stage = 'choosing' | 'starting' | 'adding' | 'done';

@Component({
	selector: 'kura-add-files-dialog',
	imports: [
		BytesPipe,
		CountPipe,
		RouterLink,
		NgIcon,
		BackgroundProgress,
		RemovableChip,
		RemovalFocus,
		TagField,
		TypedTagName,
		HlmBadgeImports,
		HlmButtonImports,
		HlmDialogImports,
		HlmLabelImports,
		HlmSwitchImports,
		SummaryGroup,
	],
	providers: [provideIcons({ lucideHistory })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex min-w-0 flex-col gap-6' },
	templateUrl: './add-files-dialog.html',
})
export class AddFilesDialog {
	protected readonly dialog = inject(BrnDialogRef);
	protected readonly context = injectBrnDialogContext<AddFilesContext>();
	private readonly additions = inject(AdditionsService);
	private readonly tagsService = inject(TagsService);
	private readonly categories = inject(CategoriesService).of(this.context.libraryId);
	private readonly libraries = inject(LibrariesService);
	private readonly router = inject(Router);
	private readonly locale = inject(LOCALE_ID);
	private readonly refocusIfLost = injectRefocusIfLost();
	private readonly addButton = viewChild<ElementRef<HTMLButtonElement>>('add');

	protected readonly tagFieldId = TAG_FIELD_ID;
	protected readonly closeGoesBack = CLOSE_GOES_BACK;
	protected readonly files = this.context.files;
	protected readonly canMakeSet = this.files.filter((file) => isAddable(file.name)).length >= 2;
	protected readonly size = this.files.reduce((total, file) => total + file.size, 0);
	protected readonly library = computed(() =>
		this.libraries.libraries.hasValue() ? this.libraries.libraries.value().find((library) => library.id === this.context.libraryId) : undefined,
	);
	protected readonly tags = signal<ChosenTag[]>([]);
	protected readonly existingTags = computed(() =>
		this.tags().flatMap(({ tag }): LeftOutTag[] => (tag.id === null ? [] : [{ id: tag.id, name: tag.name }])),
	);
	protected readonly oneOfTheirTags = (tag: LeftOutTag): string => `${tag.name} is one of their tags already.`;
	protected readonly archive = signal(false);
	protected readonly makeSet = signal(false);
	protected readonly stage = signal<Stage>('choosing');
	protected readonly starting = computed(() => this.stage() === 'starting');
	protected readonly error = signal<string | null>(null);
	protected readonly results = signal<FileResult[]>([]);
	protected readonly stopped = signal(false);
	private readonly addition = signal<Addition | null>(null);
	private readonly archived = signal(false);
	private readonly madeSet = signal(false);
	private sending: Subscription | null = null;
	private resolving = Promise.resolve();

	protected readonly progress = computed<BackgroundWork>(() => ({
		name: 'Adding files',
		status: 'Adding',
		done: this.results().length,
		total: this.files.length,
		unit: 'files',
	}));
	protected readonly added = computed(() =>
		this.results().filter((result) => result.added?.outcome === 'added' || result.added?.outcome === 'deletedBefore'),
	);
	protected readonly waiting = computed(() => this.results().filter((result) => result.added?.outcome === 'waiting'));
	protected readonly already = computed(() => this.results().filter((result) => result.added?.outcome === 'already'));
	protected readonly deletedBefore = computed(() => this.results().filter((result) => result.added?.outcome === 'deletedBefore'));
	protected readonly failed = computed(() => this.results().filter((result) => result.error !== undefined));
	protected readonly addedSummary = computed(() => {
		const added = this.added().length;
		const files = count(added, this.locale, 'file');
		const asSet = this.madeSet() && added >= 2;
		if (this.stopped()) return `Stopped after adding ${files} of ${this.files.length}${asSet ? ', as a set' : ''}.`;
		if (added === 0) return 'No files were added.';
		if (this.archived()) return `Added ${files}${asSet ? ' as a set' : ''}, archived.`;
		return `Added ${files} to the inbox${asSet ? ' as a set' : ''}.`;
	});
	protected readonly triageable = computed(() => this.added().length > 0 && !this.archived());
	protected readonly reading = computed(() => this.added().length > 0 && this.unread() !== 0);
	protected readonly paused = computed(() => this.library()?.indexing?.paused === true);
	protected readonly checkError = signal<string | null>(null);
	private readonly unread = signal<number | null>(null);
	private checks = 0;
	private destroyed = false;

	constructor() {
		inject(DestroyRef).onDestroy(() => {
			this.destroyed = true;
			this.sending?.unsubscribe();
		});
		effect(() => {
			this.library();
			if (this.stage() !== 'done' || this.added().length === 0) return;
			untracked(() => this.checkUnread());
		});
	}

	protected addTag(typed: string): Promise<void> {
		this.resolving = this.resolving.then(() => this.resolveTag(typed));
		return this.resolving;
	}

	private async resolveTag(typed: string): Promise<void> {
		this.error.set(null);
		try {
			const resolved = await this.tagsService.resolve(this.context.libraryId, typed);
			const tag = { ...resolved, categoryId: resolved.categoryId ?? this.categories.default()?.id ?? null };
			if (!this.tags().some((chosen) => chosen.tag.name === tag.name)) this.tags.update((tags) => [...tags, { typed, tag }]);
		} catch (error) {
			this.error.set(apiErrorMessage(error));
		}
	}

	protected removeTag(chosen: ChosenTag): void {
		this.tags.update((tags) => tags.filter((other) => other !== chosen));
	}

	protected removeLastTag(): void {
		this.tags.update((tags) => tags.slice(0, -1));
	}

	protected async start(): Promise<void> {
		if (this.stage() !== 'choosing' || this.files.length === 0) return;
		this.stage.set('starting');
		this.error.set(null);
		await this.resolving;
		if (this.destroyed) return;
		if (this.error()) {
			this.chooseAgain();
			return;
		}
		const archive = this.archive();
		const makeSet = this.canMakeSet && this.makeSet();
		let addition: Addition;
		try {
			addition = await this.additions.start(this.context.libraryId, {
				tags: this.tags().map((chosen) => chosen.typed),
				archive,
				makeSet,
			});
		} catch (error) {
			if (this.destroyed) return;
			this.error.set(apiErrorMessage(error));
			this.chooseAgain();
			return;
		}
		if (this.destroyed) return;
		this.addition.set(addition);
		this.archived.set(archive);
		this.madeSet.set(makeSet);
		this.stage.set('adding');
		const unaddable = this.files.filter((file) => !isAddable(file.name));
		this.results.set(unaddable.map((file) => failure(file.name, `Couldn't add ${file.name}: ${WHAT_KURA_READS}`)));
		this.sending = from(this.files.filter((file) => isAddable(file.name)))
			.pipe(
				mergeMap(
					(file) =>
						this.additions.add(this.context.libraryId, addition.id, file).pipe(
							map((added): FileResult => ({ name: file.name, added })),
							catchError((error: unknown) => of(failure(file.name, apiErrorMessage(error)))),
						),
					AT_ONCE,
				),
			)
			.subscribe({
				next: (result) => this.results.update((results) => [...results, result]),
				complete: () => this.stage.set('done'),
			});
	}

	private chooseAgain(): void {
		this.stage.set('choosing');
		this.refocusIfLost(() => this.addButton()?.nativeElement.focus());
	}

	protected stop(): void {
		this.sending?.unsubscribe();
		this.sending = null;
		this.stopped.set(true);
		this.stage.set('done');
	}

	protected checkUnread(): void {
		const addition = this.addition();
		if (addition === null) return;
		const check = ++this.checks;
		this.additions.get(this.context.libraryId, addition.id).then(
			(batch) => {
				if (check !== this.checks) return;
				this.checkError.set(null);
				this.unread.set(batch.waiting);
			},
			(error: unknown) => {
				if (check === this.checks) this.checkError.set(apiErrorMessage(error));
			},
		);
	}

	protected triage(): void {
		const folder = this.addition()?.folder ?? '';
		const q = folder === '' ? 'inbox' : `folder:${quoted(folder)} inbox`;
		this.dialog.close();
		void this.router.navigate(['/libraries', this.context.libraryId, 'triage'], { queryParams: { q }, state: CLOSE_GOES_BACK });
	}
}

function failure(name: string, error: string): FileResult {
	return { name, error, errorNamesFile: error.startsWith(`Couldn't add ${name}`) };
}

export function injectAddFilesDialog(): (context: AddFilesContext) => void {
	const dialogs = inject(HlmDialogService);
	return (context) => {
		dialogs.open<void, AddFilesContext>(AddFilesDialog, { context, autoFocus: `#${TAG_FIELD_ID}` });
	};
}
