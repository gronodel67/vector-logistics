\set ON_ERROR_STOP on
BEGIN;
DO $$
BEGIN
    IF current_database() !~ '_forum_load$' OR EXISTS (SELECT 1 FROM users) OR EXISTS (SELECT 1 FROM forum_topics) THEN
        RAISE EXCEPTION 'Use an empty, isolated *_forum_load database.';
    END IF;
END
$$;
INSERT INTO users (id,name,email,password,email_verified_at,role)
SELECT i, 'Fixture ' || i, 'forum-load-' || i || '@example.test', 'disabled-fixture-login', now(),'player'
FROM generate_series(1,2000) AS g(i);
INSERT INTO forum_profiles (user_id,handle,display_name)
SELECT id, 'load_' || id, name FROM users;
INSERT INTO forum_topics (id,category,user_id,title,slug,language,kind,published_at,next_seq)
SELECT i, (ARRAY['transport','industry','contracts','help','ideas','general'])[1+(i%6)],
    1+i%2000,
    CASE WHEN i%2 = 0 THEN 'Маршрут поставок и разъезд ' ELSE 'Freight routing and turnout ' END
    || CASE WHEN i%31 = 0 THEN 'm6.2042.18 ' ELSE '' END || i,
    'fixture-' || i, CASE WHEN i%2 = 0 THEN 'ru' ELSE 'en' END, 'topic',
    now() - (i%60) * interval '1 day' - (i%1440) * interval '1 minute', 11
FROM generate_series(1,10000) AS g(i);
ALTER TABLE forum_posts DISABLE TRIGGER forum_post_activity;
INSERT INTO forum_posts (id, topic_id, user_id, seq, body, plain, published_at)
SELECT (t.id-1)*10+s, t.id, CASE WHEN s=1 THEN t.user_id ELSE 1+(t.id+s)%2000 END, s, msg, msg, t.published_at + s*interval '1 second'
FROM forum_topics t CROSS JOIN generate_series(1,10) AS s
CROSS JOIN LATERAL (
    SELECT CASE WHEN t.language='ru' THEN 'Проверили доставку грузов между станциями и портом.'
        ELSE 'We tested the delivery of cargo between stations and the port.' END
        || CASE WHEN (t.id+s)%41 = 0 THEN ' steelworks вагон светофор' ELSE '' END AS msg
) AS sample;
ALTER TABLE forum_posts ENABLE TRIGGER forum_post_activity;
INSERT INTO forum_topic_activity SELECT * FROM forum_activity_source;
INSERT INTO forum_topic_tags (topic_id,tag)
SELECT id, CASE WHEN id%2 = 0 THEN 'rail' ELSE 'cargo' END FROM forum_topics;
SELECT setval(pg_get_serial_sequence('users','id'), (SELECT max(id) FROM users));
SELECT setval(pg_get_serial_sequence('forum_topics','id'), (SELECT max(id) FROM forum_topics));
SELECT setval(pg_get_serial_sequence('forum_posts','id'), (SELECT max(id) FROM forum_posts));
COMMIT;
ANALYZE forum_topics;
ANALYZE forum_posts;
ANALYZE forum_topic_activity;
ANALYZE forum_topic_tags;
SELECT (SELECT count(*) FROM users) AS accounts,
       (SELECT count(*) FROM forum_topics) AS topics,
       (SELECT count(*) FROM forum_posts) AS posts;
