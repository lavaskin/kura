import { DecimalPipe } from '@angular/common';
import {
	afterNextRender,
	ChangeDetectionStrategy,
	Component,
	computed,
	effect,
	ElementRef,
	inject,
	Injector,
	input,
	linkedSignal,
	signal,
	untracked,
	viewChild,
} from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { TagCompletion } from '@app/models/tag';
import { CategoriesService } from '@app/services/categories.service';
import { RecentSearchesService } from '@app/services/recent-searches.service';
import { TagsService } from '@app/services/tags.service';
import { BrowseQuery, browseQueryParams, DEFAULT_QUERY, newSeed, orderOf } from '@app/shared/browse-query';
import { isTerm, replaceWord, searchOrder, searchTermFor, termCompletions, termHint, wordAt } from '@app/shared/search';
import { BrnAutocomplete } from '@spartan-ng/brain/autocomplete';
import { HlmAutocompleteImports } from '@spartan-ng/helm/autocomplete';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { ImageList } from './image-list';

const COMPLETE_AFTER_MS = 100;

interface Suggestion {
	id: string;
	text: string;
	label: string | null;
	tag: TagCompletion | null;
	result: string;
	caret: number;
	runs: boolean;
	continues: boolean;
}

@Component({
	selector: 'kura-search-box',
	imports: [DecimalPipe, HlmAutocompleteImports, HlmLabelImports, HlmSkeletonImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-2' },
	templateUrl: './search-box.html',
})
export class SearchBox {
	readonly libraryId = input.required<string>();

	protected readonly list = inject(ImageList);
	private readonly tags = inject(TagsService);
	private readonly categoriesService = inject(CategoriesService);
	private readonly recentSearches = inject(RecentSearchesService);
	private readonly router = inject(Router);
	private readonly route = inject(ActivatedRoute);
	private readonly injector = inject(Injector);
	private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
	private readonly autocomplete = viewChild(BrnAutocomplete);
	private readonly searched = computed(() => this.list.query().search);

	protected readonly text = linkedSignal(this.searched);
	private readonly caret = linkedSignal(() => this.text().length);
	private readonly word = computed(() => wordAt(this.text(), this.caret()));
	private readonly completed = signal<{ start: number; tags: TagCompletion[] }>({ start: 0, tags: [] });
	private readonly ratings = computed(() => this.list.library()?.ratings === true);
	private readonly recent = computed(() => this.recentSearches.of(this.libraryId())());
	private picked = false;

	protected readonly categories = computed(() => this.categoriesService.of(this.libraryId()));
	protected readonly loading = signal(false);
	protected readonly showingRecent = computed(() => this.text().trim() === '');
	protected readonly suggestions = computed<Suggestion[]>(() => {
		const text = this.text();
		if (this.showingRecent()) {
			return this.recent().map((search) => ({
				id: `recent ${search}`,
				text: search,
				label: null,
				tag: null,
				result: search,
				caret: search.length,
				runs: true,
				continues: false,
			}));
		}
		const word = this.word();
		const terms = termCompletions(word.word, this.ratings()).map((term) => ({
			id: `term ${term.term}`,
			text: term.term,
			label: term.label,
			tag: null,
			...this.replaced(text, term.term, term.finished),
			runs: false,
			continues: !term.finished,
		}));
		const tags = this.usableTags().map((tag) => ({
			id: `tag ${tag.id}`,
			text: tag.name,
			label: null,
			tag,
			...this.replaced(text, searchTermFor(tag.name), true),
			runs: false,
			continues: false,
		}));
		return [...terms, ...tags];
	});
	protected readonly hint = computed(() => {
		const word = this.word().word;
		if (this.showingRecent() || word === '') return null;
		return termHint(word) ?? (isTerm(word) || word.includes('*') ? null : 'No tags match.');
	});
	protected readonly suggestionText = (suggestion: Suggestion): string => suggestion.result;

	constructor() {
		effect((onCleanup) => {
			const word = this.word();
			const libraryId = this.libraryId();
			if (this.showingRecent() || word.word === '' || isTerm(word.word) || word.word.includes('*')) {
				this.completed.set({ start: word.start, tags: [] });
				this.loading.set(false);
				return;
			}
			let cancelled = false;
			this.loading.set(untracked(() => this.usableTags()).length === 0);
			const timer = setTimeout(async () => {
				try {
					const tags = await this.tags.autocomplete(libraryId, word.word);
					if (!cancelled) this.completed.set({ start: word.start, tags });
				} catch {
					if (!cancelled) this.completed.set({ start: word.start, tags: [] });
				} finally {
					if (!cancelled) this.loading.set(false);
				}
			}, COMPLETE_AFTER_MS);
			onCleanup(() => {
				cancelled = true;
				clearTimeout(timer);
			});
		});
		effect(() => {
			if (this.suggestions().length === 0 && this.hint() === null && !this.loading()) untracked(() => this.autocomplete()?.close());
		});
		this.host.addEventListener('keydown', (event) => this.escape(event), { capture: true });
	}

	protected moved(event: Event): void {
		const field = event.target as HTMLInputElement;
		this.caret.set(field.selectionStart ?? field.value.length);
	}

	protected focused(): void {
		if (this.showingRecent() && this.recent().length > 0) this.autocomplete()?.open();
	}

	protected keydown(event: KeyboardEvent): void {
		if (event.key !== 'Enter') return;
		if (this.picked) {
			this.picked = false;
			return;
		}
		this.submit();
	}

	protected pick(suggestion: Suggestion | null | undefined): void {
		if (!suggestion) return;
		this.picked = true;
		setTimeout(() => (this.picked = false));
		const field = this.field();
		if (field) {
			field.value = suggestion.result;
			field.setSelectionRange(suggestion.caret, suggestion.caret);
		}
		this.text.set(suggestion.result);
		this.caret.set(suggestion.caret);
		if (suggestion.runs) {
			this.submit();
		} else if (suggestion.continues) {
			afterNextRender(() => this.autocomplete()?.open(), { injector: this.injector });
		}
	}

	private submit(): void {
		const search = this.text().trim();
		const query = this.list.query();
		const next: BrowseQuery = { ...query, search, sort: searchOrder(search) ? DEFAULT_QUERY.sort : query.sort };
		if (orderOf(next) === 'random' && orderOf(query) !== 'random') next.seed = newSeed();
		this.autocomplete()?.close();
		this.text.set(search);
		void this.router.navigate([], { relativeTo: this.route, queryParams: browseQueryParams(next), queryParamsHandling: 'merge' });
	}

	private escape(event: KeyboardEvent): void {
		if (event.key !== 'Escape') return;
		event.stopPropagation();
		event.preventDefault();
		const autocomplete = this.autocomplete();
		if (autocomplete?.isExpanded()) {
			autocomplete.close();
			return;
		}
		this.text.set(this.searched());
		const field = this.field();
		if (field) field.value = this.searched();
		field?.blur();
	}

	private usableTags(): TagCompletion[] {
		const completed = this.completed();
		return completed.start === this.word().start ? completed.tags : [];
	}

	private replaced(text: string, replacement: string, finished: boolean): { result: string; caret: number } {
		const replaced = replaceWord(text, this.word(), replacement, finished);
		return { result: replaced.text, caret: replaced.caret };
	}

	private field(): HTMLInputElement | null {
		return this.host.querySelector('input');
	}
}
