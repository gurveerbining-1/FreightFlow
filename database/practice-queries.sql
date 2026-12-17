-- =============================================================================================
-- FreightFlow — SQL practice queries
-- Run against the app's database after it has seeded sample data:
--   docker compose exec db psql -U freightflow -d freightflow
--   \i database/practice-queries.sql          (or paste one query at a time)
-- Each query is one interview-style question, from basic to advanced.
-- =============================================================================================

-- 1. INNER JOIN + filter: which trailers are in the yard right now, and where?
SELECT t.trailer_number, t.type, l.code AS location, v.arrived_at
FROM trailers t
JOIN yard_visits v           ON v.trailer_id = t.id AND v.departed_at IS NULL
LEFT JOIN yard_locations l   ON l.id = v.yard_location_id      -- LEFT: some aren't parked yet
ORDER BY l.code NULLS FIRST;

-- 2. NOT EXISTS (anti-join): trailers that are NOT in the yard.
SELECT t.trailer_number, t.carrier
FROM trailers t
WHERE NOT EXISTS (
    SELECT 1 FROM yard_visits v WHERE v.trailer_id = t.id AND v.departed_at IS NULL
);

-- 3. LEFT JOIN + IS NULL: free yard locations (same idea as #2, different technique).
SELECT l.code, l.type
FROM yard_locations l
LEFT JOIN yard_visits v ON v.yard_location_id = l.id AND v.departed_at IS NULL
WHERE l.is_active AND v.id IS NULL
ORDER BY l.type, l.code;

-- 4. GROUP BY + conditional aggregation: occupancy per location type.
SELECT l.type,
       COUNT(*)                                        AS total_spots,
       COUNT(v.id)                                     AS occupied,
       ROUND(100.0 * COUNT(v.id) / COUNT(*), 1)        AS occupancy_pct
FROM yard_locations l
LEFT JOIN yard_visits v ON v.yard_location_id = l.id AND v.departed_at IS NULL
WHERE l.is_active
GROUP BY l.type
ORDER BY l.type;

-- 5. FILTER clause + HAVING: mechanics' open workload; only those with any open work.
SELECT m.full_name,
       COUNT(*) FILTER (WHERE w.status IN ('Assigned', 'InProgress'))  AS open_jobs,
       COUNT(*) FILTER (WHERE w.status = 'Completed')                  AS completed_jobs,
       COALESCE(SUM(w.labor_hours), 0)                                 AS hours_logged
FROM mechanics m
JOIN work_orders w ON w.assigned_mechanic_id = m.id
GROUP BY m.id, m.full_name
HAVING COUNT(*) FILTER (WHERE w.status IN ('Assigned', 'InProgress')) > 0
ORDER BY open_jobs DESC;

-- 6. CASE + ORDER BY on an ordinal column: open work orders, most urgent first.
--    (priority is stored as an integer precisely so this ORDER BY is correct)
SELECT w.number, t.trailer_number, w.title,
       CASE w.priority WHEN 4 THEN 'Critical' WHEN 3 THEN 'High' WHEN 2 THEN 'Medium' ELSE 'Low' END AS priority,
       w.status,
       now() - w.created_at AS age
FROM work_orders w
JOIN trailers t ON t.id = w.trailer_id
WHERE w.status NOT IN ('Completed', 'Cancelled')
ORDER BY w.priority DESC, w.created_at;

-- 7. The business rule as SQL: trailers that SHOULD be out of service
--    (open High/Critical work) — compare with what the app stored. Any mismatch = a bug.
SELECT t.trailer_number, t.service_status,
       BOOL_OR(w.priority >= 3 AND w.status NOT IN ('Completed', 'Cancelled')) AS should_be_out
FROM trailers t
LEFT JOIN work_orders w ON w.trailer_id = t.id
GROUP BY t.id, t.trailer_number, t.service_status
HAVING (t.service_status = 'OutOfService') <>
       COALESCE(BOOL_OR(w.priority >= 3 AND w.status NOT IN ('Completed', 'Cancelled')), false);
-- (expected result: zero rows)

-- 8. Date arithmetic: trailers overdue for 90-day preventive maintenance.
SELECT trailer_number,
       last_preventive_maintenance_at::date                       AS last_pm,
       (now()::date - last_preventive_maintenance_at::date)       AS days_since
FROM trailers
WHERE last_preventive_maintenance_at IS NULL
   OR last_preventive_maintenance_at <= now() - interval '90 days'
ORDER BY days_since DESC NULLS FIRST;

-- 9. CTE + window function: average dwell time per carrier, and each visit's rank within its carrier.
WITH visits AS (
    SELECT t.carrier, t.trailer_number,
           COALESCE(v.departed_at, now()) - v.arrived_at AS dwell
    FROM yard_visits v
    JOIN trailers t ON t.id = v.trailer_id
)
SELECT carrier, trailer_number,
       date_trunc('minute', dwell)                                          AS dwell,
       RANK()   OVER (PARTITION BY carrier ORDER BY dwell DESC)             AS rank_in_carrier,
       date_trunc('minute', AVG(dwell) OVER (PARTITION BY carrier))         AS carrier_avg_dwell
FROM visits
ORDER BY carrier, rank_in_carrier;

-- 10. LAG window function: time between consecutive status changes of each work order
--     ("how long did it sit in each status?") from the audit table.
SELECT w.number,
       h.to_status,
       h.occurred_at,
       h.occurred_at - LAG(h.occurred_at) OVER (PARTITION BY h.work_order_id ORDER BY h.occurred_at, h.id)
           AS time_in_previous_status
FROM work_order_history h
JOIN work_orders w ON w.id = h.work_order_id
ORDER BY w.number, h.occurred_at, h.id;

-- 11. Turnaround KPI: average hours from opened to completed, per work-order type.
SELECT type,
       COUNT(*)                                                             AS completed,
       ROUND(AVG(EXTRACT(EPOCH FROM closed_at - created_at) / 3600)::numeric, 1) AS avg_hours
FROM work_orders
WHERE status = 'Completed'
GROUP BY type;

-- 12. Inspection failure rate by component (which parts fail most?).
SELECT component,
       COUNT(*)                                             AS times_checked,
       COUNT(*) FILTER (WHERE NOT passed)                   AS failures,
       ROUND(100.0 * COUNT(*) FILTER (WHERE NOT passed) / COUNT(*), 1) AS failure_pct
FROM inspection_items
GROUP BY component
ORDER BY failures DESC, component;

-- 13. Prove the partial unique index protects the data. This INSERT must FAIL with
--     "duplicate key value violates unique constraint ux_yard_visits_one_active_per_trailer"
--     because TRL-1001 is already in the yard. (Wrapped in a transaction and rolled back.)
BEGIN;
INSERT INTO yard_visits (trailer_id, arrived_at, checked_in_by)
SELECT id, now(), 'sql practice' FROM trailers WHERE trailer_number = 'TRL-1001';
ROLLBACK;

-- 14. EXPLAIN: does PostgreSQL use our index for "work order by number"?
EXPLAIN ANALYZE
SELECT * FROM work_orders WHERE number = 'WO-1001';
