// The end-to-end suite's build (`ng build --configuration e2e`): the addresses of e2e/settings.ts.
export const environment = {
  production: true,
  apiUrl: 'http://localhost:5399/api',
  sentryDsn: '',
  defaultLanguage: 'en',
  supabase: {
    url: 'http://localhost:5400',
    publishableKey: 'e2e',
  },
};
