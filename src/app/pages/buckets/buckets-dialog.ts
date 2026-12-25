import { DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, ElementRef, inject, signal, untracked, viewChild, viewChildren } from '@angular/core';
import { Router } from '@angular/router';
import { LoadErrorLine } from '@app/components/load-error-line/load-error-line';
import { RemovableChip } from '@app/components/removable-chip/removable-chip';
import { LeftOutTag, TagField } from '@app/components/tag-field/tag-field';
import { BucketsService } from '@app/services/buckets.service';
import { CategoriesService } from '@app/services/categories.service';
import { injectAfterRender } from '@app/shared/after-render';
import { apiErrorMessage } from '@app/shared/api';
import { CLOSE_GOES_BACK } from '@app/shared/back-to-grid';
import { injectRefocusIfLost } from '@app/shared/focus-lost';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';

const FIELD_ID = 'bucket-field';

interface BucketsContext {
	libraryId: string;
	starting: boolean;
}

@Component({
	selector: 'kura-buckets-dialog',
	imports: [LoadErrorLine, RemovableChip, TagField, HlmButtonImports, HlmDialogImports, HlmLabelImports, HlmSkeletonImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-6' },
	templateUrl: './buckets-dialog.html',
})
export class BucketsDialog {
	protected readonly dialog = inject(BrnDialogRef);
	private readonly document = inject(DOCUMENT);
	private readonly afterRender = injectAfterRender();
	private readonly router = inject(Router);
	private readonly context = injectBrnDialogContext<BucketsContext>();

	protected readonly libraryId = this.context.libraryId;
	protected readonly starting = this.context.starting;
	protected readonly fieldId = FIELD_ID;
	protected readonly categories = inject(CategoriesService).of(this.libraryId);
	protected readonly buckets = inject(BucketsService).fresh(this.libraryId);
	protected readonly bucketTags = computed(() => this.buckets.list().map((bucket) => bucket.tag));
	protected readonly inABucket = (tag: LeftOutTag): string => {
		const key = this.buckets.list().find((bucket) => bucket.tag.id === tag.id)?.key;
		return `${tag.name} is on ${key} already.`;
	};
	private readonly chips = viewChildren(RemovableChip);
	private readonly loadError = viewChild(LoadErrorLine);
	private readonly refocusIfLost = injectRefocusIfLost();
	private readonly closeButton = viewChild<ElementRef<HTMLButtonElement>>('close');
	protected readonly error = signal<string | null>(null);

	constructor() {
		effect(() => {
			if (this.buckets.ready()) untracked(() => this.focusNext());
		});
	}

	protected async reload(): Promise<void> {
		await this.buckets.reload();
		if (this.buckets.failed()) this.refocusIfLost(() => this.loadError()?.focus());
	}

	protected async add(name: string): Promise<void> {
		if ((await this.change(() => this.buckets.add(name))) && this.buckets.full()) this.focusNext();
	}

	protected async remove(tagId: number): Promise<void> {
		if (await this.change(() => this.buckets.remove(tagId))) this.focusNext();
	}

	protected start(): void {
		this.dialog.close();
		void this.router.navigate(['/libraries', this.libraryId, 'buckets'], { queryParamsHandling: 'preserve', state: CLOSE_GOES_BACK });
	}

	private focusNext(): void {
		this.afterRender(() =>
			(this.document.getElementById(FIELD_ID) ?? this.chips().at(-1) ?? this.closeButton()?.nativeElement)?.focus(),
		);
	}

	private async change(request: () => Promise<void>): Promise<boolean> {
		this.error.set(null);
		try {
			await request();
			return true;
		} catch (error) {
			this.error.set(apiErrorMessage(error));
			return false;
		}
	}
}

export interface BucketsDialogs {
	start(libraryId: string): void;
	edit(libraryId: string, closedTo: HTMLElement): void;
}

export function injectBucketsDialog(): BucketsDialogs {
	const dialogs = inject(HlmDialogService);
	const open = (context: BucketsContext, restoreFocus: HTMLElement | true): void => {
		dialogs.open<void, BucketsContext>(BucketsDialog, { context, autoFocus: `#${FIELD_ID}`, restoreFocus });
	};
	return {
		start: (libraryId) => open({ libraryId, starting: true }, true),
		edit: (libraryId, closedTo) => open({ libraryId, starting: false }, closedTo),
	};
}
