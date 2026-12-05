<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::table('users', function (Blueprint $table): void {
            $table->string('role', 16)->default('player');
            $table->text('totp_secret')->nullable();
            $table->bigInteger('totp_counter')->nullable();
            $table->unsignedBigInteger('session_epoch')->default(0);
            $table->timestampTz('closed_at')->nullable();
        });
        Schema::create('personal_access_tokens', function (Blueprint $table): void {
            $table->id();
            $table->morphs('tokenable');
            $table->string('name');
            $table->string('token', 64)->unique();
            $table->text('abilities')->nullable();
            $table->timestampTz('last_used_at')->nullable();
            $table->timestampTz('expires_at')->nullable()->index();
            $table->timestampsTz();
        });
        Schema::create('content_entries', function (Blueprint $table): void {
            $table->id();
            $table->string('kind', 12);
            $table->string('key', 100);
            $table->unique(['kind', 'key']);
        });
        Schema::create('content_revisions', function (Blueprint $table): void {
            $table->id();
            $table->foreignId('entry_id')->constrained('content_entries');
            $table->string('locale', 2);
            $table->foreignId('author_id')->nullable()->constrained('users')->nullOnDelete();
            $table->jsonb('document');
            $table->text('markdown');
            $table->timestampTz('created_at');
            $table->unique(['entry_id', 'locale', 'id']);
        });
        Schema::create('published_locales', function (Blueprint $table): void {
            $table->foreignId('entry_id')->constrained('content_entries');
            $table->string('locale', 2);
            $table->foreignId('revision_id');
            $table->timestampTz('published_at');
            $table->string('category', 48);
            $table->string('title', 120);
            $table->text('synonyms');
            $table->primary(['entry_id', 'locale']);
            $table->foreign(['entry_id', 'locale', 'revision_id'])->references(['entry_id', 'locale', 'id'])->on('content_revisions');
            $table->index(['locale', 'published_at', 'entry_id']);
        });
        Schema::create('scheduled_publications', function (Blueprint $table): void {
            $table->foreignId('entry_id')->constrained('content_entries');
            $table->string('locale', 2);
            $table->foreignId('revision_id');
            $table->foreignId('actor_id')->nullable()->constrained('users')->nullOnDelete();
            $table->timestampTz('publish_at')->index();
            $table->primary(['entry_id', 'locale']);
            $table->foreign(['entry_id', 'locale', 'revision_id'])->references(['entry_id', 'locale', 'id'])->on('content_revisions');
        });
        Schema::create('content_catalogue', function (Blueprint $table): void {
            $table->boolean('singleton')->primary();
            $table->unsignedBigInteger('version');
        });
        DB::table('content_catalogue')->insert(['singleton' => true, 'version' => 1]);
        Schema::create('media', function (Blueprint $table): void {
            $table->uuid('id')->primary();
            $table->string('path')->unique();
            $table->string('sha256', 64);
            $table->string('origin', 300);
            $table->foreignId('author_id')->nullable()->constrained('users')->nullOnDelete();
            $table->timestampTz('created_at');
        });
        Schema::create('published_media', function (Blueprint $table): void {
            $table->foreignId('revision_id')->constrained('content_revisions');
            $table->foreignUuid('media_id')->constrained('media');
            $table->primary(['revision_id', 'media_id']);
        });
        Schema::create('audit_events', function (Blueprint $table): void {
            $table->id();
            $table->foreignId('actor_id')->nullable()->constrained('users')->nullOnDelete();
            $table->string('action', 48);
            $table->unsignedBigInteger('target_id');
            $table->timestampTz('created_at')->index();
        });

        DB::statement("ALTER TABLE users ADD CHECK (role IN ('player', 'editor', 'moderator', 'admin'))");
        DB::statement("ALTER TABLE content_entries ADD CHECK (kind IN ('help', 'news'))");
        DB::statement("ALTER TABLE content_revisions ADD CHECK (locale IN ('ru', 'en'))");
        DB::statement("ALTER TABLE content_catalogue ADD CHECK (singleton)");
        DB::statement('CREATE EXTENSION IF NOT EXISTS pg_trgm WITH SCHEMA public');
        DB::statement('ALTER TABLE published_locales ADD COLUMN search_vector tsvector NOT NULL');
        DB::statement('CREATE INDEX published_search_gin ON published_locales USING gin (search_vector)');
        DB::statement("CREATE INDEX published_trgm_gin ON published_locales USING gin ((lower(title || ' ' || synonyms)) gin_trgm_ops)");
    }

    public function down(): void
    {
        foreach (['audit_events', 'published_media', 'media', 'content_catalogue', 'scheduled_publications', 'published_locales', 'content_revisions', 'content_entries', 'personal_access_tokens'] as $name) {
            Schema::dropIfExists($name);
        }
        Schema::table('users', fn (Blueprint $table) => $table->dropColumn(['role', 'totp_secret', 'totp_counter', 'session_epoch', 'closed_at']));
    }
};
