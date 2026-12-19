import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { inject } from '@angular/core';
import { ResolveFn } from '@angular/router';
import { TagsService } from '@app/services/tags.service';

export const tagTitle: ResolveFn<string> = async (route) => {
	try {
		return (await inject(TagsService).details(route.paramMap.get('id') ?? '', Number(route.paramMap.get('tagId')))).tag.name;
	} catch (error) {
		return error instanceof HttpErrorResponse && error.status === HttpStatusCode.NotFound ? 'Tag not found' : 'Tag';
	}
};
