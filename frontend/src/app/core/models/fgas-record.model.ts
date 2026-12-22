import type { ApiQuery, ApiSchemas } from '../api/api-types';

export type FGasRecord = ApiSchemas['FGasRecordDto'];

/** Who voided a record, when and why. */
export type FGasVoid = ApiSchemas['FGasVoidDto'];

/** Who did the work and the certificates that were valid on the day. */
export type FGasSignature = ApiSchemas['FGasSignatureDto'];

export type UpsertFGasRecordRequest = ApiSchemas['UpsertFGasRecordRequest'];

/**
 * A page of the F-Gas register: `search` matches the client's name or code, the gas, or the quote or
 * repair number; `from` (inclusive) and `to` (exclusive) are moments; sortable by `recordedAt` (the
 * default, newest first), `client`, `gas`, `kilograms`, `co2` and `store`.
 */
export type FGasRegisterQuery = ApiQuery<'/api/fgas-records/register'>;

/** An F-Gas record as a row of the register, with its client and its quote or repair. */
export type FGasRegisterItem = ApiSchemas['FGasRegisterItemDto'];

/** What the register's records of one gas add up to: put in and taken out apart, without the voided ones. */
export type FGasTotal = ApiSchemas['FGasTotalDto'];
