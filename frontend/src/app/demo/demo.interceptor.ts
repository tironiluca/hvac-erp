import {
  HttpErrorResponse,
  HttpEvent,
  HttpInterceptorFn,
  HttpParams,
  HttpRequest,
  HttpResponse,
} from '@angular/common/http';
import { from, Observable, switchMap, timer } from 'rxjs';
import { environment } from '../../environments/environment';
import { DemoApi } from './demo-api';
import { DemoData } from './demo-data';

let api: Promise<DemoApi> | undefined;

/** The demo's API, built once per tab from `demo/data.json` (beside index.html). */
export function demoApi(): Promise<DemoApi> {
  api ??= fetch('demo/data.json')
    .then((response) => {
      if (!response.ok) throw new Error(`demo/data.json: ${response.status}`);
      return response.json() as Promise<DemoData>;
    })
    .then((data) => new DemoApi(data));
  return api;
}

/** A short pause, so loading states show as they would against a real server. */
const LATENCY_MS = 120;

/**
 * Answers every call to the API from {@link DemoApi} in the browser; nothing leaves the tab.
 * Only in the demo build (`ng build --configuration demo`).
 */
export const demoInterceptor: HttpInterceptorFn = (req, next) => {
  if (!req.url.startsWith(environment.apiUrl)) {
    return next(req);
  }
  return from(demoApi()).pipe(
    switchMap((demo) => timer(LATENCY_MS).pipe(switchMap(() => answer(demo, req)))),
  );
};

function answer(demo: DemoApi, req: HttpRequest<unknown>): Observable<HttpEvent<unknown>> {
  return new Observable<HttpEvent<unknown>>((subscriber) => {
    const url = new URL(req.urlWithParams, 'https://demo.invalid');
    const path =
      url.pathname.replace(new URL(environment.apiUrl).pathname, '').replace(/\/$/, '') || '/';
    const params = new URLSearchParams(url.search);
    mergeParams(params, req.params);
    const { status, body } = demo.handle({
      method: req.method,
      path,
      params,
      body: req.body instanceof FormData ? null : req.body,
    });
    if (status >= 400) {
      subscriber.error(
        new HttpErrorResponse({ status, statusText: 'Demo', url: req.url, error: body }),
      );
      return;
    }
    subscriber.next(
      new HttpResponse({
        status,
        body: req.responseType === 'blob' ? new Blob([JSON.stringify(body)]) : body,
        url: req.url,
      }),
    );
    subscriber.complete();
  });
}

function mergeParams(target: URLSearchParams, params: HttpParams): void {
  for (const key of params.keys()) {
    if (target.has(key)) continue;
    for (const value of params.getAll(key) ?? []) target.append(key, value);
  }
}
