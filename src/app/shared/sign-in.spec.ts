import { afterSignIn } from './sign-in';

describe('afterSignIn', () => {
	it('goes back to the page asked for, with its search', () => {
		expect(afterSignIn('/libraries/teyvat?q=hu_tao')).toBe('/libraries/teyvat?q=hu_tao');
	});

	it.each([undefined, '', 'https://attacker.example/', '//attacker.example/', '/\\attacker.example/', '/\t/attacker.example/', 'libraries/teyvat', '/sign-in'])(
		'goes to the libraries instead of %s, so a link can never send someone signing in to another site',
		(then) => {
			expect(afterSignIn(then)).toBe('/');
		},
	);
});
