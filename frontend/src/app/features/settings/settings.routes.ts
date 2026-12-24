import { Routes } from '@angular/router';
import { adminGuard, platformAdminGuard, settingsGuard } from '../../core/guards/admin.guard';
import { moduleGuard } from '../../core/guards/module.guard';
import { SettingsLayoutComponent } from './layout/settings-layout.component';

const referenceList = () =>
  import('./reference-lists/reference-list.component').then((m) => m.ReferenceListComponent);

/** The company's reference lists: one screen, told which list by `data.list`. */
const REFERENCE_LIST_ROUTES: Routes = [
  { path: 'installers', list: 'installers' },
  { path: 'operators', list: 'operators' },
  { path: 'client-sources', list: 'clientSources' },
  { path: 'products', list: 'products' },
  { path: 'product-types', list: 'productTypes' },
  { path: 'service-items', list: 'serviceItems' },
  { path: 'extra-types', list: 'extraTypes' },
  { path: 'incentive-schemes', list: 'incentiveSchemes' },
  { path: 'price-lists', list: 'priceLists' },
].map(({ path, list }) => ({
  path,
  data: { crumb: `settingsTree.sections.${list}.title`, list },
  loadComponent: referenceList,
}));

const overview = () =>
  import('./overview/settings-overview.component').then((m) => m.SettingsOverviewComponent);
const branding = () =>
  import('./branding-settings/branding-settings.component').then(
    (m) => m.BrandingSettingsComponent,
  );

/**
 * Settings as a tree: `/settings` → `deployment` (platform administrators) and `company` (the
 * current company's Admins) → `company/stores/:storeId`. `data.crumb` names a step of the
 * breadcrumb trail; see `settings-tree.ts`.
 */
export const SETTINGS_ROUTES: Routes = [
  {
    path: '',
    component: SettingsLayoutComponent,
    canActivate: [settingsGuard],
    data: { crumb: 'settingsTree.title' },
    children: [
      { path: '', pathMatch: 'full', loadComponent: overview },
      {
        path: 'deployment',
        canActivate: [platformAdminGuard],
        data: { crumb: 'settingsTree.levels.deployment.title' },
        children: [
          { path: '', pathMatch: 'full', loadComponent: overview, data: { level: 'deployment' } },
          {
            // The deployment's look: the login page's, and every company's without its own.
            path: 'look',
            data: { crumb: 'settingsTree.sections.deploymentLook.title', scope: 'deployment' },
            loadComponent: branding,
          },
          {
            path: 'companies',
            data: { crumb: 'settingsTree.sections.companies.title' },
            loadComponent: () =>
              import('./tenants/tenants.component').then((m) => m.TenantsComponent),
          },
          {
            // The lookups every company shares: statuses, VAT options, day slots and types.
            path: 'lookups',
            data: { crumb: 'settingsTree.sections.structuralLookups.title' },
            loadComponent: () =>
              import('./structural-lookups/structural-lookups.component').then(
                (m) => m.StructuralLookupsComponent,
              ),
          },
          {
            // What the server does on its own, and how it last went.
            path: 'jobs',
            data: { crumb: 'settingsTree.sections.backgroundJobs.title' },
            loadComponent: () =>
              import('./background-jobs/background-jobs.component').then(
                (m) => m.BackgroundJobsComponent,
              ),
          },
        ],
      },
      {
        path: 'company',
        canActivate: [adminGuard],
        data: { crumb: 'settingsTree.levels.company.title' },
        children: [
          { path: '', pathMatch: 'full', loadComponent: overview, data: { level: 'company' } },
          {
            path: 'details',
            data: { crumb: 'settingsTree.sections.companyDetails.title' },
            loadComponent: () =>
              import('./company/company-settings.component').then(
                (m) => m.CompanySettingsComponent,
              ),
          },
          {
            // The current company's own look, which its members see once signed in.
            path: 'look',
            data: { crumb: 'settingsTree.sections.companyLook.title', scope: 'company' },
            loadComponent: branding,
          },
          {
            path: 'pdf-templates',
            data: { crumb: 'settingsTree.sections.pdfTemplates.title' },
            loadComponent: () =>
              import('./pdf-templates/pdf-templates.component').then(
                (m) => m.PdfTemplatesComponent,
              ),
          },
          {
            path: 'members',
            data: { crumb: 'settingsTree.sections.members.title' },
            loadComponent: () =>
              import('./members/members.component').then((m) => m.MembersComponent),
          },
          ...REFERENCE_LIST_ROUTES,
          {
            path: 'crews',
            data: { crumb: 'settingsTree.sections.crews.title' },
            loadComponent: () => import('./crews/crews.component').then((m) => m.CrewsComponent),
          },
          {
            path: 'installation-times',
            data: { crumb: 'settingsTree.sections.installationTimes.title' },
            loadComponent: () =>
              import('./installation-times/installation-times.component').then(
                (m) => m.InstallationTimesComponent,
              ),
          },
          {
            path: 'attention-limits',
            data: { crumb: 'settingsTree.sections.attentionLimits.title' },
            loadComponent: () =>
              import('./attention-limits/attention-limits.component').then(
                (m) => m.AttentionLimitsComponent,
              ),
          },
          {
            // Which indoor units each outdoor one takes.
            path: 'unit-matrices',
            data: { crumb: 'settingsTree.sections.unitMatrices.title' },
            children: [
              {
                path: '',
                pathMatch: 'full',
                loadComponent: () =>
                  import('./unit-matrices/unit-matrices.component').then(
                    (m) => m.UnitMatricesComponent,
                  ),
              },
              {
                path: ':productId',
                data: { crumb: 'admin.unitMatrices.crumb', crumbDetail: true },
                loadComponent: () =>
                  import('./unit-matrices/unit-matrix.component').then(
                    (m) => m.UnitMatrixComponent,
                  ),
              },
            ],
          },
          {
            path: 'erp-connection',
            canActivate: [moduleGuard('Erp')],
            data: { crumb: 'settingsTree.sections.erpConnection.title' },
            loadComponent: () =>
              import('./erp-connection/erp-connection.component').then(
                (m) => m.ErpConnectionComponent,
              ),
          },
          {
            path: 'erp-exports',
            canActivate: [moduleGuard('Erp')],
            data: { crumb: 'settingsTree.sections.erpExports.title' },
            loadComponent: () =>
              import('./erp-exports/erp-exports.component').then((m) => m.ErpExportsComponent),
          },
          {
            path: 'audit-log',
            data: { crumb: 'settingsTree.sections.auditLog.title' },
            loadComponent: () =>
              import('./audit-log/audit-log.component').then((m) => m.AuditLogComponent),
          },
          {
            path: 'stores',
            data: { crumb: 'settingsTree.groups.stores' },
            children: [
              {
                path: '',
                pathMatch: 'full',
                loadComponent: () =>
                  import('./stores/stores.component').then((m) => m.StoresComponent),
              },
              {
                path: ':storeId',
                data: { crumb: 'settingsTree.levels.store.title', crumbDetail: true },
                loadComponent: () =>
                  import('./store-settings/store-settings.component').then(
                    (m) => m.StoreSettingsComponent,
                  ),
              },
            ],
          },
        ],
      },
      // Addresses from before the tree, kept for bookmarks and links in old e-mails.
      { path: 'branding', redirectTo: 'company/look' },
      { path: 'portal-branding', redirectTo: 'deployment/look' },
      { path: 'tenants', redirectTo: 'deployment/companies' },
      { path: 'pdf-templates', redirectTo: 'company/pdf-templates' },
      { path: 'stores', redirectTo: 'company/stores' },
      { path: 'members', redirectTo: 'company/members' },
      { path: 'erp-connection', redirectTo: 'company/erp-connection' },
      { path: 'erp-exports', redirectTo: 'company/erp-exports' },
      { path: '**', redirectTo: '' },
    ],
  },
];
