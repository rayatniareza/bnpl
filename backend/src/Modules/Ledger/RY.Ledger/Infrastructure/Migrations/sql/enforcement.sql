CREATE FUNCTION ledger.immutable() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'Immutable ledger record' USING ERRCODE = '23514';
END $$;

CREATE TRIGGER immutable_history BEFORE UPDATE OR DELETE ON ledger.account_history
    FOR EACH ROW EXECUTE FUNCTION ledger.immutable();
CREATE TRIGGER immutable_keys BEFORE UPDATE OR DELETE ON ledger.idempotency
    FOR EACH ROW EXECUTE FUNCTION ledger.immutable();
CREATE TRIGGER immutable_runs BEFORE UPDATE OR DELETE ON ledger.integrity_runs
    FOR EACH ROW EXECUTE FUNCTION ledger.immutable();
CREATE TRIGGER immutable_parties BEFORE DELETE OR UPDATE OF id,party_type,source_module,external_reference_id ON ledger.parties
    FOR EACH ROW EXECUTE FUNCTION ledger.immutable();
CREATE TRIGGER immutable_accounts BEFORE DELETE OR UPDATE OF id,code,account_type,normal_balance,parent_id,level,
    is_posting,is_system,currency,party_policy,party_type,created_at ON ledger.accounts
    FOR EACH ROW EXECUTE FUNCTION ledger.immutable();

-- Since parent and level cannot change, strict descent also excludes cycles.
CREATE FUNCTION ledger.check_parent() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog AS $$
BEGIN
    IF NEW.parent_id IS NOT NULL AND NOT EXISTS (
        SELECT FROM ledger.accounts WHERE id = NEW.parent_id AND NOT is_posting
        AND account_type = NEW.account_type AND level = NEW.level - 1
    ) THEN
        RAISE EXCEPTION 'Invalid account parent' USING ERRCODE = '23514';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER check_parent BEFORE INSERT ON ledger.accounts FOR EACH ROW EXECUTE FUNCTION ledger.check_parent();

CREATE TRIGGER period_identity BEFORE DELETE OR UPDATE OF id,code,start_date,end_date_exclusive,opened_at,opened_by ON ledger.periods
    FOR EACH ROW EXECUTE FUNCTION ledger.immutable();
CREATE TRIGGER closed_period BEFORE UPDATE ON ledger.periods FOR EACH ROW WHEN (OLD.status = 'Closed')
    EXECUTE FUNCTION ledger.immutable();

-- Lock the same row used for submission. AFTER also catches data-modifying CTEs
-- that attempt to change the header and its lines in a single statement.
CREATE FUNCTION ledger.check_line() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog AS $$
BEGIN
    IF TG_OP = 'UPDATE' AND NEW.journal_id <> OLD.journal_id THEN
        RAISE EXCEPTION 'Cannot move a line' USING ERRCODE = '23514';
    END IF;
    PERFORM FROM ledger.journals WHERE id = CASE WHEN TG_OP = 'DELETE' THEN OLD.journal_id ELSE NEW.journal_id END
        AND status = 'Draft' FOR UPDATE;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'Lines require a draft journal' USING ERRCODE = '23514';
    END IF;
    RETURN NULL;
END $$;
CREATE TRIGGER check_line AFTER INSERT OR UPDATE OR DELETE ON ledger.journal_lines
    FOR EACH ROW EXECUTE FUNCTION ledger.check_line();

-- FOR SHARE takes row locks without granting posting clients UPDATE on master data.
CREATE FUNCTION ledger.check_journal() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.status <> 'Draft' THEN
            RAISE EXCEPTION 'Start with a draft' USING ERRCODE = '23514';
        END IF;
        RETURN NEW;
    END IF;

    IF OLD.status = 'Draft' AND NEW.status IN ('Draft','Cancelled') THEN RETURN NEW; END IF;
    IF OLD.status = 'PendingApproval' AND NEW.status = 'Rejected' THEN RETURN NEW; END IF;
    IF NOT ((OLD.status = 'Draft' AND NEW.status = 'PendingApproval') OR
            (OLD.status = 'PendingApproval' AND NEW.status = 'Posted')) THEN
        RAISE EXCEPTION 'Invalid journal transition' USING ERRCODE = '23514';
    END IF;

    -- Read committed takes a fresh snapshot after waiting for a line writer.
    IF current_setting('transaction_isolation') = 'repeatable read' THEN
        RAISE EXCEPTION 'Posting requires fresh reads or serializable isolation' USING ERRCODE = '25000';
    END IF;
    PERFORM pg_advisory_xact_lock(804004);
    PERFORM FROM ledger.periods WHERE id = NEW.period_id AND status = 'Open'
        AND start_date <= NEW.accounting_date AND NEW.accounting_date < end_date_exclusive FOR SHARE;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'No applicable open period' USING ERRCODE = '23514';
    END IF;

    -- SUM(bigint) is numeric. No narrowing or floating point comparison.
    IF NOT EXISTS (
        SELECT FROM ledger.journal_lines WHERE journal_id = NEW.id
        HAVING count(*) >= 2 AND sum(CASE direction WHEN 'Debit' THEN amount_rial ELSE -amount_rial END) = 0
    ) THEN
        RAISE EXCEPTION 'Unbalanced journal' USING ERRCODE = '23514';
    END IF;

    PERFORM FROM ledger.accounts a JOIN ledger.journal_lines l ON l.account_id = a.id
        WHERE l.journal_id = NEW.id ORDER BY a.id FOR SHARE OF a;
    PERFORM FROM ledger.parties p JOIN ledger.journal_lines l ON l.party_id = p.id
        WHERE l.journal_id = NEW.id ORDER BY p.id FOR SHARE OF p;
    IF EXISTS (
        SELECT FROM ledger.journal_lines l JOIN ledger.accounts a ON a.id = l.account_id
        LEFT JOIN ledger.parties p ON p.id = l.party_id
        WHERE l.journal_id = NEW.id AND (
            NOT a.is_posting OR a.status <> 'Active' OR
            (a.party_policy = 'Required' AND l.party_id IS NULL) OR
            (l.party_id IS NOT NULL AND (a.party_policy = 'Prohibited' OR p.status <> 'Active' OR
                (a.party_type IS NOT NULL AND p.party_type <> a.party_type))))
    ) THEN
        RAISE EXCEPTION 'Invalid posting account or party' USING ERRCODE = '23514';
    END IF;

    IF NEW.reversal_of_id IS NOT NULL THEN
        IF NOT EXISTS (SELECT FROM ledger.journals WHERE id = NEW.reversal_of_id
            AND status = 'Posted' AND reversal_of_id IS NULL) OR EXISTS (
            SELECT FROM (SELECT * FROM ledger.journal_lines WHERE journal_id = NEW.id) r
            FULL JOIN (SELECT * FROM ledger.journal_lines WHERE journal_id = NEW.reversal_of_id) o USING (line_number)
            WHERE r.id IS NULL OR o.id IS NULL OR r.account_id <> o.account_id OR r.party_id IS DISTINCT FROM o.party_id
                OR r.direction = o.direction OR r.amount_rial <> o.amount_rial
        ) THEN
            RAISE EXCEPTION 'Invalid full reversal' USING ERRCODE = '23514';
        END IF;
    END IF;
    RETURN NEW;
END $$;
REVOKE ALL ON FUNCTION ledger.check_journal() FROM PUBLIC;
CREATE TRIGGER journal_identity BEFORE DELETE OR UPDATE OF id,journal_number,source_module,source_reference_id,
    created_by,created_at,reversal_of_id,corrects_id ON ledger.journals FOR EACH ROW EXECUTE FUNCTION ledger.immutable();
CREATE TRIGGER submitted_content BEFORE UPDATE OF journal_type,accounting_date,period_id,description,currency,
    source_event_type,external_reference,correlation_id,submitted_at,submitted_by ON ledger.journals
    FOR EACH ROW WHEN (OLD.status <> 'Draft') EXECUTE FUNCTION ledger.immutable();
CREATE TRIGGER journal_transition BEFORE INSERT OR UPDATE ON ledger.journals
    FOR EACH ROW EXECUTE FUNCTION ledger.check_journal();

-- The trigger owner has write access; the calling role need not have any.
-- Never rely on a session setting or nesting depth alone for authorization.
CREATE FUNCTION ledger.check_balance_writer() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog AS $$
BEGIN
    IF NOT EXISTS (SELECT FROM pg_class WHERE oid = TG_RELID AND relowner = current_user::regrole)
       OR (pg_trigger_depth() = 1 AND current_setting('ledger.rebuilding',true) IS DISTINCT FROM 'on') THEN
        RAISE EXCEPTION 'Derived balances are read-only' USING ERRCODE = '42501';
    END IF;
    RETURN NULL;
END $$;
CREATE TRIGGER guard_balances BEFORE INSERT OR UPDATE OR DELETE OR TRUNCATE ON ledger.balances
    FOR EACH STATEMENT EXECUTE FUNCTION ledger.check_balance_writer();

CREATE FUNCTION ledger.project_posting() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $$
BEGIN
    INSERT INTO ledger.balances AS b(account_id,party_id,currency,total_debit,total_credit)
    SELECT account_id,party_id,currency,
           sum(CASE direction WHEN 'Debit' THEN amount_rial ELSE 0 END),
           sum(CASE direction WHEN 'Credit' THEN amount_rial ELSE 0 END)
    FROM ledger.journal_lines WHERE journal_id = NEW.id
    GROUP BY GROUPING SETS ((account_id,currency),(account_id,currency,party_id))
    HAVING grouping(party_id) = 1 OR party_id IS NOT NULL
    ORDER BY account_id,party_id
    ON CONFLICT (account_id,party_id,currency) DO UPDATE
        SET total_debit = b.total_debit + excluded.total_debit,
            total_credit = b.total_credit + excluded.total_credit;
    RETURN NULL;
END $$;
REVOKE ALL ON FUNCTION ledger.project_posting() FROM PUBLIC;
CREATE TRIGGER project_posting AFTER UPDATE ON ledger.journals FOR EACH ROW
    WHEN (OLD.status = 'PendingApproval' AND NEW.status = 'Posted') EXECUTE FUNCTION ledger.project_posting();

CREATE FUNCTION ledger.rebuild_balances() RETURNS void LANGUAGE plpgsql SECURITY DEFINER
    SET search_path = pg_catalog SET ledger.rebuilding = 'on' AS $$
BEGIN
    PERFORM pg_advisory_xact_lock(804004);
    DELETE FROM ledger.balances;
    INSERT INTO ledger.balances(account_id,party_id,currency,total_debit,total_credit)
    SELECT l.account_id,l.party_id,l.currency,
           sum(CASE l.direction WHEN 'Debit' THEN l.amount_rial ELSE 0 END),
           sum(CASE l.direction WHEN 'Credit' THEN l.amount_rial ELSE 0 END)
    FROM ledger.journal_lines l JOIN ledger.journals j ON j.id = l.journal_id WHERE j.status = 'Posted'
    GROUP BY GROUPING SETS ((l.account_id,l.currency),(l.account_id,l.currency,l.party_id))
    HAVING grouping(l.party_id) = 1 OR l.party_id IS NOT NULL;
END $$;
REVOKE ALL ON FUNCTION ledger.rebuild_balances() FROM PUBLIC;
