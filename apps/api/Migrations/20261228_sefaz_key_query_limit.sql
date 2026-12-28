-- Persistent per-CNPJ quota for the SEFAZ consChNFe service.
-- Apply this migration before enabling /api/nfe/consultar-chave in an environment.
CREATE TABLE IF NOT EXISTS public.sefaz_key_query_attempts (
    id BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    cnpj VARCHAR(14) NOT NULL CHECK (cnpj ~ '^[0-9]{14}$'),
    requested_at TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE INDEX IF NOT EXISTS ix_sefaz_key_query_attempts_cnpj_requested_at
    ON public.sefaz_key_query_attempts (cnpj, requested_at DESC);

-- Keep operational storage bounded; run periodically (e.g. daily).
DELETE FROM public.sefaz_key_query_attempts
WHERE requested_at < now() - interval '2 days';
