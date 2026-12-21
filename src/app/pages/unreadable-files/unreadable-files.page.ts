import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, resource, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { LibraryFallback } from '@app/components/library-fallback/library-fallback';
import { LoadError } from '@app/components/load-error/load-error';
import { SelectionActions } from '@app/components/selection-actions/selection-actions';
import { UnreadableFile } from '@app/models/library';
import { ImagesService } from '@app/services/images.service';
import { UnreadableFilesService } from '@app/services/unreadable-files.service';
import { apiErrorMessage } from '@app/shared/api';
import { injectBackToSettings } from '@app/shared/back-to-settings';
import { BytesPipe } from '@app/shared/bytes-pipe';
import { CountPipe } from '@app/shared/count-pipe';
import { injectOpenLibrary } from '@app/shared/open-library';
import { Selection } from '@app/shared/selection';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
	lucideArrowLeft,
	lucideEye,
	lucideEyeOff,
	lucideFileCheck,
	lucideFolderOpen,
	lucideRotateCw,
	lucideTrash2,
} from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';

type FileAction = (libraryId: string, ids: number[]) => Promise<void>;

@Component({
	selector: 'kura-unreadable-files-page',
	imports: [
		DatePipe,
		BytesPipe,
		CountPipe,
		RouterLink,
		NgIcon,
		EmptyState,
		LibraryFallback,
		LoadError,
		SelectionActions,
		HlmBadgeImports,
		HlmButtonImports,
		HlmCheckboxImports,
		HlmSkeletonImports,
	],
	providers: [
		provideIcons({ lucideArrowLeft, lucideEye, lucideEyeOff, lucideFileCheck, lucideFolderOpen, lucideRotateCw, lucideTrash2 }),
	],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 flex-col' },
	templateUrl: './unreadable-files.page.html',
})
export class UnreadableFilesPage {
	readonly id = input.required<string>();

	private readonly service = inject(UnreadableFilesService);
	private readonly images = inject(ImagesService);

	protected readonly library = injectOpenLibrary(this.id);
	protected readonly backToSettings = injectBackToSettings();
	private readonly libraryId = computed(() => this.library()?.id);
	private readonly listChanges = computed(() => {
		const library = this.library();
		if (!library) return null;
		return {
			id: library.id,
			version: [library.state, library.unreadableCount, library.ignoredCount, library.indexedAt].join(':'),
		};
	});

	protected readonly files = resource({
		params: () => {
			const id = this.libraryId();
			return id === undefined ? undefined : { id };
		},
		loader: ({ params }) => this.service.list(params.id),
	});
	protected readonly placeholders = [1, 2, 3];
	private readonly list = computed(() => (this.files.hasValue() ? this.files.value() : []));
	protected readonly selection = new Selection(() => this.list().map((file) => file.id));
	protected readonly selected = computed(() => this.list().filter((file) => this.selection.ids().has(file.id)));
	protected readonly allSelected = computed(() => this.list().length > 0 && this.selected().length === this.list().length);
	protected readonly someSelected = computed(() => this.selected().length > 0 && !this.allSelected());
	protected readonly anyRetryable = computed(() => this.selected().some((file) => file.retryable));
	protected readonly anyNotIgnored = computed(() => this.selected().some((file) => !file.ignored));
	protected readonly anyIgnored = computed(() => this.selected().some((file) => file.ignored));
	protected readonly acting = signal(false);
	protected readonly actionError = signal<string | null>(null);

	constructor() {
		let seen: { id: string; version: string } | null = null;
		effect(() => {
			const changes = this.listChanges();
			if (changes === null) return;
			if (seen?.id === changes.id && seen.version !== changes.version) untracked(() => this.files.reload());
			seen = changes;
		});
		effect(() => {
			const listed = new Set(this.list().map((file) => file.id));
			const gone = [...untracked(this.selection.ids)].filter((id) => !listed.has(id));
			if (gone.length > 0) untracked(() => this.selection.remove(gone));
		});
	}

	protected selectAll(checked: boolean): void {
		if (checked) {
			this.selection.selectAll();
		} else {
			this.selection.clear();
		}
	}

	protected retry(): Promise<void> {
		return this.act((id, ids) => this.service.retry(id, ids), (file) => file.retryable);
	}

	protected ignore(ignored: boolean): Promise<void> {
		return this.act((id, ids) => this.service.ignore(id, ids, ignored), (file) => file.ignored !== ignored);
	}

	protected delete(): Promise<void> {
		return this.act((id, ids) => this.service.delete(id, ids), () => true);
	}

	protected async showInFolder(file: UnreadableFile): Promise<void> {
		const id = this.libraryId();
		if (id === undefined) return;
		this.actionError.set(null);
		try {
			await this.images.showInFolder(id, file.id);
		} catch (error) {
			this.actionError.set(apiErrorMessage(error));
		}
	}

	private async act(action: FileAction, appliesTo: (file: UnreadableFile) => boolean): Promise<void> {
		const id = this.libraryId();
		const ids = this.selected().filter(appliesTo).map((file) => file.id);
		if (id === undefined || ids.length === 0) return;
		this.actionError.set(null);
		this.acting.set(true);
		try {
			await action(id, ids);
			this.selection.clear();
		} catch (error) {
			this.actionError.set(apiErrorMessage(error));
		} finally {
			this.acting.set(false);
			this.files.reload();
		}
	}
}
