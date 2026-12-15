-- Ithaca product metrics (ADR-0041): daily counts from our own tables, read-only. No table, row or setting is changed.
--
-- Production, from a checkout on your machine (docs/deployment.md → Product metrics):
--   ssh deploy@<vps-ip> 'cd /opt/ithaca && docker compose -f docker-compose.prod.yml exec -T db \
--     psql -U ithaca -d ithaca -v days=14 -v tz=Asia/Amman' < scripts/metrics.sql
-- Locally (docker compose up -d db):
--   psql "postgresql://ithaca:<password>@localhost:5433/ithaca" -f scripts/metrics.sql
--
-- Variables: days (default 14) = how many days back, today included; tz (default UTC) = the time zone days are cut in.
-- Reading it:
--   new_users     users created that day: anonymous visitors who started something solo (ADR-0039) plus new accounts.
--                 Anonymous users are deleted after 30 idle days, so days older than that undercount.
--   accounts      of those, the ones that are accounts now (registered then, or later from an anonymous start).
--   solo_decks    Just swipe decks (solo By mood and By taste are not decks: ADR-0038, ADR-0033).
--   swipes        solo swipes. votes = room swipes.
--   mood_queries  By mood requests, solo and rooms.
--   rooms         rooms created. rooms_2plus = of those, rooms anyone besides the host joined (members, guests included).
--   results       rooms that reached a result that day; matches = of those, a real match (everyone said yes).
--   guests        guests who joined a room (people without an account, from a share link).
--   imports       Letterboxd imports started.

\set ON_ERROR_STOP on
\if :{?days}
\else
  \set days 14
\endif
\if :{?tz}
\else
  \set tz UTC
\endif

BEGIN READ ONLY;
SET LOCAL TIME ZONE :'tz';

WITH days AS (
  SELECT d::date AS day
  FROM generate_series(current_date - (:days::int - 1), current_date, interval '1 day') AS d
),
counts AS (
  SELECT
    days.day,
    (SELECT count(*) FROM users u WHERE u.created_at::date = days.day)                                AS new_users,
    (SELECT count(*) FROM users u WHERE u.created_at::date = days.day AND NOT u.is_anonymous)         AS accounts,
    (SELECT count(*) FROM decks d WHERE d.created_at::date = days.day AND d.user_id IS NOT NULL)      AS solo_decks,
    (SELECT count(*) FROM swipes s WHERE s.created_at::date = days.day)                               AS swipes,
    (SELECT count(*) FROM mood_queries m WHERE m.created_at::date = days.day)                         AS mood_queries,
    (SELECT count(*) FROM rooms r WHERE r.created_at::date = days.day)                                AS rooms,
    (SELECT count(*) FROM rooms r
      WHERE r.created_at::date = days.day
        AND (SELECT count(*) FROM room_members rm WHERE rm.room_id = r.id) >= 2)                     AS rooms_2plus,
    (SELECT count(*) FROM votes v WHERE v.created_at::date = days.day)                                AS votes,
    (SELECT count(*) FROM rooms r WHERE r.decided_at::date = days.day)                                AS results,
    (SELECT count(*) FROM rooms r WHERE r.decided_at::date = days.day AND r.result_kind = 'Match')    AS matches,
    (SELECT count(*) FROM room_members rm WHERE rm.joined_at::date = days.day AND rm.guest_id IS NOT NULL) AS guests,
    (SELECT count(*) FROM import_jobs j WHERE j.created_at::date = days.day)                          AS imports
  FROM days
)
SELECT day, new_users, accounts, solo_decks, swipes, mood_queries, rooms, rooms_2plus, votes, results, matches, guests,
       imports
FROM (
  SELECT 0 AS part, day::text AS day, new_users, accounts, solo_decks, swipes, mood_queries, rooms, rooms_2plus, votes,
         results, matches, guests, imports
  FROM counts
  UNION ALL
  SELECT 1, 'total', sum(new_users), sum(accounts), sum(solo_decks), sum(swipes), sum(mood_queries), sum(rooms),
         sum(rooms_2plus), sum(votes), sum(results), sum(matches), sum(guests), sum(imports)
  FROM counts
) AS report
ORDER BY part, day DESC;

COMMIT;
