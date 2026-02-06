-- Migration: Add UNIQUE constraint to journaledemails.id
-- Purpose: Prevent duplicate email processing via race condition
-- Date: 2026-02-06
-- Author: Claude Code

-- ========================================
-- Step 1: Check for existing duplicates
-- ========================================
-- This query will show any duplicate IDs that currently exist.
-- If duplicates are found, they must be manually cleaned up before running the constraint addition.

SELECT id, COUNT(*) as count
FROM journaledemails
GROUP BY id
HAVING COUNT(*) > 1;

-- ========================================
-- Step 2: Add UNIQUE constraint on id
-- ========================================
-- The 'id' column contains the Graph API message ID, which is unique per email.
-- Using IF NOT EXISTS for idempotent execution (safe to run multiple times).

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conname = 'journaledemails_id_unique'
          AND conrelid = 'journaledemails'::regclass
    ) THEN
        ALTER TABLE journaledemails
        ADD CONSTRAINT journaledemails_id_unique UNIQUE (id);

        RAISE NOTICE 'Constraint journaledemails_id_unique created successfully';
    ELSE
        RAISE NOTICE 'Constraint journaledemails_id_unique already exists, skipping';
    END IF;
END $$;

-- ========================================
-- Step 3: Add index on internetmessageid
-- ========================================
-- This improves lookup performance for the internetmessageid column.
-- CREATE INDEX IF NOT EXISTS makes this idempotent.

CREATE INDEX IF NOT EXISTS idx_journaledemails_internetmessageid
ON journaledemails(internetmessageid);

RAISE NOTICE 'Index idx_journaledemails_internetmessageid created or already exists';

-- ========================================
-- Step 4: Verify constraints (informational)
-- ========================================
-- This query shows all constraints on the journaledemails table.

SELECT
    conname AS constraint_name,
    contype AS constraint_type,
    pg_get_constraintdef(oid) AS constraint_definition
FROM pg_constraint
WHERE conrelid = 'journaledemails'::regclass
ORDER BY conname;
