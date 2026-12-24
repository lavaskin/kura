export interface Session {
	device: 'this' | 'other';
	signedIn: boolean;
	passwordSet: boolean;
	network: boolean;
	address: string | null;
}
