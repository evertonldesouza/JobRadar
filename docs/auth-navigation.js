(function attachAuthNavigation(root) {
    const returnKey = 'jobradar_auth_return';
    const navigation = Object.freeze({
        readRequest(search, storage) {
            const params = new URLSearchParams(search || '');
            const form = params.get('auth');
            if (form !== 'login' && form !== 'register') return null;
            if (params.get('returnTo') === 'profile') storage.setItem(returnKey, 'profile');
            params.delete('auth');
            params.delete('returnTo');
            return { form, cleanedSearch: params.toString() };
        },
        consumeReturnTarget(storage) {
            if (storage.getItem(returnKey) !== 'profile') return null;
            storage.removeItem(returnKey);
            return 'profile.html';
        },
        clearReturnTarget(storage) {
            storage.removeItem(returnKey);
        }
    });
    root.JobRadarAuthNavigation = navigation;
    if (typeof module !== 'undefined' && module.exports) module.exports = navigation;
})(typeof window !== 'undefined' ? window : globalThis);
