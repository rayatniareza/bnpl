using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace RY.Risk.Infrastructure.Migrations;

[DbContext(typeof(RiskDbContext))]
[Migration("20261220195000_InitialRisk")]
internal sealed class InitialRisk : Migration
{
    protected override void BuildTargetModel(ModelBuilder modelBuilder) => RiskDbContextModelSnapshot.BuildRiskModel(modelBuilder);

    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE SCHEMA IF NOT EXISTS risk;
        CREATE TABLE risk.policies (
            id uuid PRIMARY KEY,
            code varchar(40) NOT NULL UNIQUE,
            revision integer NOT NULL CHECK (revision > 0),
            version_ids uuid[] NOT NULL,
            record jsonb NOT NULL CHECK (jsonb_typeof(record) = 'object')
        );
        CREATE INDEX ix_risk_policy_versions ON risk.policies USING gin (version_ids);

        CREATE FUNCTION risk.guard_approved_versions() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF EXISTS (
                SELECT 1 FROM jsonb_array_elements(OLD.record -> 'Versions') approved
                WHERE approved ->> 'ApprovedAt' IS NOT NULL AND NOT EXISTS (
                    SELECT 1 FROM jsonb_array_elements(NEW.record -> 'Versions') candidate
                    WHERE candidate - 'Status' = approved - 'Status'
                )
            ) THEN
                RAISE EXCEPTION 'Approved risk policy terms are immutable' USING ERRCODE = '23514';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER approved_policy_versions_immutable BEFORE UPDATE ON risk.policies
        FOR EACH ROW EXECUTE FUNCTION risk.guard_approved_versions();
        CREATE TABLE risk.assessments (
            id uuid PRIMARY KEY,
            application_id uuid NOT NULL,
            assessed_at timestamptz NOT NULL,
            record jsonb NOT NULL CHECK (jsonb_typeof(record) = 'object')
        );
        CREATE INDEX ix_risk_assessments_time ON risk.assessments (assessed_at DESC, id DESC);
        CREATE INDEX ix_risk_assessments_application ON risk.assessments (application_id, assessed_at DESC, id DESC);

        CREATE FUNCTION risk.reject_assessment_change() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            RAISE EXCEPTION 'Risk assessments are append-only' USING ERRCODE = '23514';
        END;
        $$;
        CREATE TRIGGER assessments_append_only BEFORE UPDATE OR DELETE OR TRUNCATE ON risk.assessments
        FOR EACH STATEMENT EXECUTE FUNCTION risk.reject_assessment_change();
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DROP TABLE risk.assessments;
        DROP FUNCTION risk.reject_assessment_change();
        DROP TABLE risk.policies;
        DROP FUNCTION risk.guard_approved_versions();
        """);
}
