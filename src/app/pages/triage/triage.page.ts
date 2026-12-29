import { Component, computed, effect, inject, input, signal, untracked, viewChild } from '@angular/core';
import { LibraryFallback } from '@app/components/library-fallback/library-fallback';
import { QueueHost, QueueScreen } from '@app/components/queue-screen/queue-screen';
import { TagKeysBar } from '@app/components/tag-keys-bar/tag-keys-bar';
import { Tag } from '@app/models/tag';
import { CategoriesService } from '@app/services/categories.service';
import { PresetsService } from '@app/services/presets.service';
import { Undone } from '@app/shared/image-edits';
import { injectImageQueue } from '@app/shared/image-queue';
import { keysWith, repeatDropped } from '@app/shared/keys';
import { featuresOf } from '@app/shared/library-features';
import { injectOpenLibrary } from '@app/shared/open-library';
import { onShortcut } from '@app/shared/shortcuts';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArchive } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { injectPresetsDialog } from './presets-dialog';
import { TRIAGE_KEYS, triageAction } from './triage-keys';

const RECENT_TAGS = 10;

@Component({
	selector: 'kura-triage-page',
	imports: [NgIcon, LibraryFallback, QueueScreen, TagKeysBar, HlmButtonImports],
	providers: [provideIcons({ lucideArchive })],
	hostDirectives: [QueueHost],
	templateUrl: './triage.page.html',
})
export class TriagePage {
	readonly id = input.required<string>();

	protected readonly library = injectOpenLibrary(this.id);
	private readonly presetsService = inject(PresetsService);
	private readonly categoriesService = inject(CategoriesService);
	private readonly editPresets = injectPresetsDialog();
	private readonly host = inject(QueueHost);
	private readonly screen = viewChild(QueueScreen);

	protected readonly categories = computed(() => this.categoriesService.of(this.id()));
	protected readonly presets = computed(() => this.presetsService.of(this.id()));
	protected readonly features = computed(() => featuresOf(this.library()));
	protected readonly keys = computed(() => keysWith(TRIAGE_KEYS, this.features()));
	protected readonly queue = injectImageQueue(this.id, this.library);
	private readonly edits = this.queue.edits;
	protected readonly recent = signal<Tag[]>([]);

	constructor() {
		effect(() => {
			const id = this.id();
			untracked(() => this.presetsService.fresh(id));
		});
		onShortcut((event) => this.shortcut(event));
	}

	protected archive(): Promise<void> {
		return this.queue.finish(() => this.edits.archive());
	}

	protected async addRecent(tag: Tag): Promise<void> {
		if (this.queue.ready()) await this.edits.tag(tag.id);
	}

	protected async togglePreset(key: number): Promise<void> {
		const preset = this.presets().byKey().get(key);
		if (preset && this.queue.ready()) await this.edits.toggle(preset.tag.id);
	}

	protected showPresets(): void {
		this.editPresets(this.id(), this.host.element);
	}

	protected remember(tag: Tag): void {
		const { id, name, categoryId, count } = tag;
		this.recent.update((recent) => [{ id, name, categoryId, count }, ...recent.filter((had) => had.id !== id)].slice(0, RECENT_TAGS));
	}

	protected forgetDeleted({ deletedTagId }: Undone): void {
		if (deletedTagId !== undefined) this.recent.update((recent) => recent.filter((tag) => tag.id !== deletedTagId));
	}

	private async copyPrevious(): Promise<void> {
		const from = this.queue.shownBefore;
		if (from && this.queue.ready()) await this.edits.copy(from, this.features().ratings);
	}

	private shortcut(event: KeyboardEvent): boolean {
		const action = triageAction(event);
		if (!action) return false;
		if (repeatDropped(event, action)) return true;
		switch (action.kind) {
			case 'archive':
				void this.archive();
				return true;
			case 'copy':
				void this.copyPrevious();
				return true;
			case 'preset':
				void this.togglePreset(action.key);
				return true;
			default:
				return this.screen()?.act(action) ?? false;
		}
	}
}
