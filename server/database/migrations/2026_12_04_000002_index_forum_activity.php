<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Support\Facades\DB;

return new class extends Migration
{
    public function up(): void
    {
        DB::unprepared(<<<'SQL'
CREATE TABLE forum_topic_activity (
    topic_id bigint PRIMARY KEY REFERENCES forum_topics,
    last_id bigint NOT NULL, last_at timestamptz NOT NULL, last_seq integer NOT NULL,
    user_id bigint NOT NULL REFERENCES users, replies integer NOT NULL,
    FOREIGN KEY (topic_id,last_id) REFERENCES forum_posts (topic_id,id)
);
CREATE INDEX forum_tracker_order ON forum_topic_activity (last_at DESC, topic_id DESC);
CREATE VIEW forum_activity_source AS
SELECT DISTINCT ON (topic_id) topic_id, id AS last_id, published_at AS last_at, seq AS last_seq,
    user_id, (count(*) FILTER (WHERE seq > 1) OVER (PARTITION BY topic_id))::integer AS replies
FROM forum_posts WHERE published_at IS NOT NULL AND hidden_at IS NULL
ORDER BY topic_id, seq DESC;
INSERT INTO forum_topic_activity SELECT * FROM forum_activity_source;
CREATE OR REPLACE FUNCTION forum_refresh_activity() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    target bigint := coalesce(NEW.topic_id,OLD.topic_id);
BEGIN
    IF TG_OP = 'UPDATE' AND NEW.hidden_at IS NOT DISTINCT FROM OLD.hidden_at
        AND NEW.published_at IS NOT DISTINCT FROM OLD.published_at THEN
        RETURN NULL;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM forum_posts WHERE topic_id = target AND published_at IS NOT NULL AND hidden_at IS NULL) THEN
        DELETE FROM forum_topic_activity WHERE topic_id = target;
    ELSE
        INSERT INTO forum_topic_activity SELECT * FROM forum_activity_source WHERE topic_id = target
        ON CONFLICT (topic_id) DO UPDATE SET last_id = excluded.last_id, last_at = excluded.last_at,
            last_seq = excluded.last_seq, user_id = excluded.user_id, replies = excluded.replies;
    END IF;
    RETURN NULL;
END;
$$;
CREATE TRIGGER forum_post_activity AFTER INSERT OR UPDATE OF hidden_at,published_at ON forum_posts
FOR EACH ROW EXECUTE FUNCTION forum_refresh_activity();
CREATE INDEX forum_title_fts_ru ON forum_topics USING gin (to_tsvector('russian', title)) WHERE published_at IS NOT NULL AND hidden_at IS NULL;
CREATE INDEX forum_title_fts_en ON forum_topics USING gin (to_tsvector('english', title)) WHERE published_at IS NOT NULL AND hidden_at IS NULL;
SQL);
    }

    public function down(): void
    {
        DB::unprepared(<<<'SQL'
DROP INDEX forum_title_fts_ru, forum_title_fts_en;
DROP TRIGGER forum_post_activity ON forum_posts;
DROP FUNCTION forum_refresh_activity();
DROP VIEW forum_activity_source;
DROP TABLE forum_topic_activity;
SQL);
    }
};
