import type { ApiSchemas, Narrow } from '../api/api-types';
import type { PdfLanguage } from '../i18n/languages';

/** Mirrors the backend `PdfDocumentType` enum (wire value is the name). */
export type PdfDocumentType = ApiSchemas['PdfDocumentType'];

export const PDF_DOCUMENT_TYPES: readonly PdfDocumentType[] = ['Quote', 'Repair', 'Installation'];

/** Mirrors `HvacErp.Application.Pdf.PdfTemplateDefinition`. */
export type PdfTemplateDefinition = Narrow<
  ApiSchemas['PdfTemplateDefinition'],
  { page: PdfPageConfig }
>;

export type PdfPageConfig = Narrow<
  ApiSchemas['PdfPageConfig'],
  { size: 'A4' | 'Letter'; language: PdfLanguage }
>;

export type { PdfLanguage };

export type PdfHeaderConfig = ApiSchemas['PdfHeaderConfig'];

export type PdfSection = ApiSchemas['PdfSection'];

export type PdfFooterConfig = ApiSchemas['PdfFooterConfig'];

/** `GET /api/pdf-templates` row. */
export type PdfTemplateListItem = ApiSchemas['PdfTemplateListItemDto'];

/** `GET /api/pdf-templates/{id}` — a template with its full definition. */
export type PdfTemplate = Narrow<
  ApiSchemas['PdfTemplateDto'],
  { definition: PdfTemplateDefinition }
>;

export type UpsertPdfTemplateRequest = Narrow<
  ApiSchemas['UpsertPdfTemplateRequest'],
  { definition: PdfTemplateDefinition }
>;

// --- Catalog (drives the editor UI) ----------------------------------------------------------

export type PdfTemplateCatalog = ApiSchemas['PdfTemplateCatalogDto'];

export type PdfSectionCatalogEntry = ApiSchemas['PdfSectionCatalogDto'];

export type PdfColumnOption = ApiSchemas['PdfColumnOptionDto'];

export type PdfOptionToggle = ApiSchemas['PdfOptionToggleDto'];

export type PdfFieldOption = ApiSchemas['PdfFieldOptionDto'];
