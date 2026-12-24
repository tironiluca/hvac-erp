import { Routes } from '@angular/router';

export const FGAS_ROUTES: Routes = [
  {
    path: '',
    loadComponent: () =>
      import('./fgas-register/fgas-register.component').then((m) => m.FGasRegisterComponent),
  },
];
