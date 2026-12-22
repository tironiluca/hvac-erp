import { Injectable } from '@angular/core';
import { ActivatedRouteSnapshot, BaseRouteReuseStrategy } from '@angular/router';

/**
 * Rebuilds a record's page (`/quotes/12`, `/repairs/7`) when the `:id` changes. The router would keep
 * the component, which reads the id once: going from one quote to another (global search, a new
 * revision) changed the address and left the first quote on screen.
 */
@Injectable()
export class RecordRouteReuseStrategy extends BaseRouteReuseStrategy {
  override shouldReuseRoute(future: ActivatedRouteSnapshot, curr: ActivatedRouteSnapshot): boolean {
    return super.shouldReuseRoute(future, curr) && future.params['id'] === curr.params['id'];
  }
}
