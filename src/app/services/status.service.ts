import { httpResource } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { Status } from '@app/models/status';
import { API } from '@app/shared/api';

@Injectable({ providedIn: 'root' })
export class StatusService {
	readonly status = httpResource<Status>(() => `${API}/status`);
}
