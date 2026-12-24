import { Routes } from '@angular/router';
import { adminGuard } from '../../core/guards/admin.guard';

export const CLIENTS_ROUTES: Routes = [
  {
    path: '',
    loadComponent: () =>
      import('./clients-list/clients-list.component').then((m) => m.ClientsListComponent),
  },
  {
    path: 'duplicates',
    canActivate: [adminGuard],
    loadComponent: () =>
      import('./client-duplicates/client-duplicates.component').then(
        (m) => m.ClientDuplicatesComponent,
      ),
  },
  {
    path: ':id',
    loadComponent: () =>
      import('./client-page/client-page.component').then((m) => m.ClientPageComponent),
  },
];
