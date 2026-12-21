CREATE TABLE ledger.accounts (
    id uuid PRIMARY KEY,
    code text NOT NULL UNIQUE CHECK (code <> '' AND code = btrim(code)),
    name text NOT NULL CHECK (btrim(name) <> ''),
    description text,
    account_type text NOT NULL CHECK (account_type IN ('Asset','Liability','Equity','Revenue','Expense')),
    normal_balance text NOT NULL CHECK (normal_balance IN ('Debit','Credit')),
    parent_id uuid REFERENCES ledger.accounts,
    level integer NOT NULL CHECK (level > 0 AND (parent_id IS NULL) = (level = 1)),
    is_posting boolean NOT NULL,
    is_system boolean NOT NULL,
    status text NOT NULL CHECK (status IN ('Active','Suspended','Inactive')),
    currency text NOT NULL CHECK (currency = 'IRR'),
    party_policy text NOT NULL CHECK (party_policy IN ('Required','Optional','Prohibited')),
    party_type text CHECK (party_type IS NULL OR (party_policy <> 'Prohibited' AND party_type IN
        ('Customer','Merchant','Organization','FundingPartner','Bank','Internal','Platform'))),
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL,
    version integer NOT NULL DEFAULT 1 CHECK (version > 0)
);
CREATE INDEX accounts_parent ON ledger.accounts(parent_id);

CREATE TABLE ledger.account_history (
    account_id uuid NOT NULL REFERENCES ledger.accounts,
    version integer NOT NULL,
    name text NOT NULL,
    description text,
    status text NOT NULL,
    changed_at timestamptz NOT NULL,
    changed_by uuid NOT NULL,
    reason text,
    PRIMARY KEY (account_id,version)
);

CREATE TABLE ledger.parties (
    id uuid PRIMARY KEY,
    party_type text NOT NULL CHECK (party_type IN
        ('Customer','Merchant','Organization','FundingPartner','Bank','Internal','Platform')),
    source_module text NOT NULL CHECK (btrim(source_module) <> ''),
    external_reference_id text NOT NULL CHECK (btrim(external_reference_id) <> ''),
    display_reference text NOT NULL,
    status text NOT NULL CHECK (status IN ('Active','Suspended','Inactive')),
    created_at timestamptz NOT NULL,
    UNIQUE (source_module,external_reference_id)
);
CREATE INDEX parties_lookup ON ledger.parties(party_type,display_reference,id);

CREATE TABLE ledger.periods (
    id uuid PRIMARY KEY,
    code text NOT NULL UNIQUE CHECK (btrim(code) <> ''),
    display_name text NOT NULL,
    start_date date NOT NULL,
    end_date_exclusive date NOT NULL,
    status text NOT NULL CHECK (status IN ('Open','Closed')),
    opened_at timestamptz NOT NULL,
    opened_by uuid NOT NULL,
    closed_at timestamptz,
    closed_by uuid,
    version integer NOT NULL DEFAULT 1,
    CHECK (start_date < end_date_exclusive),
    CHECK ((status = 'Closed') = (closed_at IS NOT NULL) AND (closed_at IS NULL) = (closed_by IS NULL)),
    EXCLUDE USING gist (daterange(start_date,end_date_exclusive,'[)') WITH &&)
);

CREATE SEQUENCE ledger.journal_numbers;
CREATE TABLE ledger.journals (
    id uuid PRIMARY KEY,
    journal_number text NOT NULL UNIQUE DEFAULT ('RY-J-' || to_char(nextval('ledger.journal_numbers'), 'FM9999999990000000000')),
    journal_type text NOT NULL CHECK (journal_type IN ('Standard','OpeningBalance','Adjustment','Reversal','SystemPosting')),
    status text NOT NULL CHECK (status IN ('Draft','PendingApproval','Posted','Rejected','Cancelled')),
    accounting_date date NOT NULL,
    period_id uuid NOT NULL REFERENCES ledger.periods,
    description text NOT NULL CHECK (btrim(description) <> ''),
    currency text NOT NULL CHECK (currency = 'IRR'),
    source_module text NOT NULL CHECK (btrim(source_module) <> ''),
    source_event_type text NOT NULL CHECK (btrim(source_event_type) <> ''),
    source_reference_id text NOT NULL CHECK (btrim(source_reference_id) <> ''),
    external_reference text,
    correlation_id text NOT NULL CHECK (btrim(correlation_id) <> ''),
    created_at timestamptz NOT NULL,
    created_by uuid NOT NULL,
    submitted_at timestamptz,
    submitted_by uuid,
    posted_at timestamptz,
    posted_by uuid,
    reversal_of_id uuid REFERENCES ledger.journals,
    corrects_id uuid REFERENCES ledger.journals,
    decision_reason text,
    decided_by uuid,
    decided_at timestamptz,
    version integer NOT NULL DEFAULT 1 CHECK (version > 0),
    CHECK ((journal_type = 'Reversal') = (reversal_of_id IS NOT NULL) AND reversal_of_id IS DISTINCT FROM id),
    CHECK (corrects_id IS DISTINCT FROM id),
    CHECK ((status = 'Posted') = (posted_at IS NOT NULL) AND (posted_by IS NULL) = (posted_at IS NULL)),
    CHECK ((status IN ('PendingApproval','Posted','Rejected')) = (submitted_at IS NOT NULL)
        AND (submitted_at IS NULL) = (submitted_by IS NULL)),
    CHECK (status <> 'Rejected' OR (decided_by IS NOT NULL AND decided_at IS NOT NULL AND btrim(coalesce(decision_reason,'')) <> '')),
    CHECK (source_module <> 'Backoffice' OR (posted_by <> created_by AND posted_by <> submitted_by))
);
CREATE UNIQUE INDEX journals_source ON ledger.journals(source_module,source_event_type,source_reference_id) WHERE status = 'Posted';
CREATE UNIQUE INDEX journals_reversal ON ledger.journals(reversal_of_id)
    WHERE reversal_of_id IS NOT NULL AND status IN ('PendingApproval','Posted');
CREATE INDEX journals_period ON ledger.journals(period_id,status);
CREATE INDEX journals_report ON ledger.journals(status,accounting_date,journal_number);
CREATE INDEX journals_created ON ledger.journals(created_at DESC,id);
CREATE INDEX journals_posted ON ledger.journals(posted_at DESC,id) WHERE status = 'Posted';
CREATE INDEX journals_corrected ON ledger.journals(corrects_id) WHERE corrects_id IS NOT NULL;

CREATE TABLE ledger.journal_lines (
    id uuid PRIMARY KEY,
    journal_id uuid NOT NULL REFERENCES ledger.journals,
    line_number integer NOT NULL CHECK (line_number > 0),
    account_id uuid NOT NULL REFERENCES ledger.accounts,
    party_id uuid REFERENCES ledger.parties,
    direction text NOT NULL CHECK (direction IN ('Debit','Credit')),
    amount_rial bigint NOT NULL CHECK (amount_rial > 0),
    currency text NOT NULL CHECK (currency = 'IRR'),
    description text,
    business_reference_type text,
    business_reference_id text,
    UNIQUE (journal_id,line_number)
);
CREATE INDEX lines_account ON ledger.journal_lines(account_id,journal_id);
CREATE INDEX lines_party ON ledger.journal_lines(party_id,account_id,journal_id) WHERE party_id IS NOT NULL;

CREATE TABLE ledger.idempotency (
    trusted_source text NOT NULL CHECK (btrim(trusted_source) <> ''),
    operation_type text NOT NULL CHECK (btrim(operation_type) <> ''),
    idempotency_key text NOT NULL CHECK (btrim(idempotency_key) <> ''),
    request_fingerprint text NOT NULL CHECK (btrim(request_fingerprint) <> ''),
    journal_id uuid NOT NULL REFERENCES ledger.journals,
    created_at timestamptz NOT NULL,
    PRIMARY KEY (trusted_source,operation_type,idempotency_key)
);
CREATE INDEX idempotency_journal ON ledger.idempotency(journal_id);

CREATE TABLE ledger.balances (
    account_id uuid NOT NULL REFERENCES ledger.accounts,
    party_id uuid REFERENCES ledger.parties,
    currency text NOT NULL CHECK (currency = 'IRR'),
    total_debit numeric(38,0) NOT NULL CHECK (total_debit >= 0),
    total_credit numeric(38,0) NOT NULL CHECK (total_credit >= 0),
    UNIQUE NULLS NOT DISTINCT (account_id,party_id,currency)
);
CREATE INDEX balances_party ON ledger.balances(party_id,account_id) WHERE party_id IS NOT NULL;

CREATE TABLE ledger.integrity_runs (
    id uuid PRIMARY KEY,
    verified_at timestamptz NOT NULL,
    valid boolean NOT NULL,
    report jsonb NOT NULL
);
CREATE INDEX integrity_latest ON ledger.integrity_runs(verified_at DESC,id);
