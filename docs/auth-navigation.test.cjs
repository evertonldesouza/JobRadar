const test = require('node:test');
const assert = require('node:assert/strict');
const authNavigation = require('./auth-navigation.js');

function memoryStorage() {
  const values = new Map();
  return {
    getItem: key => values.get(key) ?? null,
    setItem: (key, value) => values.set(key, String(value)),
    removeItem: key => values.delete(key)
  };
}

test('profile signup opens register and only remembers the allowlisted profile return', () => {
  const storage = memoryStorage();
  const request = authNavigation.readRequest('?auth=register&returnTo=profile', storage);
  assert.deepEqual(request, { form: 'register', cleanedSearch: '' });
  assert.equal(authNavigation.consumeReturnTarget(storage), 'profile.html');
});

test('login preserves the profile return through the Google redirect', () => {
  const storage = memoryStorage();
  authNavigation.readRequest('?auth=login&returnTo=profile', storage);
  assert.equal(authNavigation.consumeReturnTarget(storage), 'profile.html');
  assert.equal(authNavigation.consumeReturnTarget(storage), null);
});

test('returnTo cannot redirect to an arbitrary external location', () => {
  const storage = memoryStorage();
  authNavigation.readRequest('?auth=register&returnTo=https%3A%2F%2Fevil.example', storage);
  assert.equal(authNavigation.consumeReturnTarget(storage), null);
});

test('unrecognized auth form does not open the modal', () => {
  const storage = memoryStorage();
  assert.equal(authNavigation.readRequest('?auth=reset&returnTo=profile', storage), null);
  assert.equal(authNavigation.consumeReturnTarget(storage), null);
});
