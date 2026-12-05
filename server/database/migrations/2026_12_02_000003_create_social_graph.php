<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::create('friendships', function (Blueprint $table): void {
            $table->id();
            $table->foreignId('low_id')->constrained('users')->cascadeOnDelete();
            $table->foreignId('high_id')->constrained('users')->cascadeOnDelete();
            $table->foreignId('initiator_id')->constrained('users')->cascadeOnDelete();
            $table->string('state', 10);
            $table->timestampTz('requested_at');
            $table->timestampTz('changed_at');
            $table->unique(['low_id', 'high_id']);
            $table->index(['high_id', 'state', 'changed_at']);
            $table->index(['low_id', 'state', 'changed_at']);
            $table->index(['initiator_id', 'requested_at']);
        });
        Schema::create('blocks', function (Blueprint $table): void {
            $table->foreignId('blocker_id')->constrained('users')->cascadeOnDelete();
            $table->foreignId('blocked_id')->constrained('users')->cascadeOnDelete();
            $table->timestampTz('created_at');
            $table->primary(['blocker_id', 'blocked_id']);
            $table->index('blocked_id');
        });
        Schema::create('profile_comments', function (Blueprint $table): void {
            $table->id();
            $table->foreignId('wall_id')->constrained('users')->cascadeOnDelete();
            $table->foreignId('author_id')->constrained('users')->cascadeOnDelete();
            $table->string('body', 500);
            $table->unsignedInteger('revision')->default(1);
            $table->timestampTz('created_at');
            $table->timestampTz('updated_at');
            $table->timestampTz('hidden_at')->nullable();
            $table->index(['wall_id', 'created_at', 'id']);
            $table->index('author_id');
        });
        Schema::create('comment_reports', function (Blueprint $table): void {
            $table->id();
            $table->foreignId('comment_id')->constrained('profile_comments')->cascadeOnDelete();
            $table->foreignId('reporter_id')->constrained('users')->cascadeOnDelete();
            $table->unsignedInteger('revision');
            $table->string('reason', 48);
            $table->string('snapshot', 500);
            $table->timestampTz('created_at');
            $table->timestampTz('resolved_at')->nullable()->index();
            $table->unique(['comment_id', 'reporter_id', 'revision']);
        });
        DB::statement("ALTER TABLE friendships ADD CHECK (low_id < high_id AND initiator_id IN (low_id, high_id) AND state IN ('pending','accepted','declined'))");
        DB::statement('ALTER TABLE blocks ADD CHECK (blocker_id <> blocked_id)');
        DB::statement('ALTER TABLE profile_comments ADD CHECK (revision > 0 AND length(body) BETWEEN 1 AND 500)');
    }

    public function down(): void
    {
        foreach (['comment_reports', 'profile_comments', 'blocks', 'friendships'] as $name) {
            Schema::dropIfExists($name);
        }
    }
};
