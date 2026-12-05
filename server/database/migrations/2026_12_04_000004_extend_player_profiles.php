<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::table('profiles', function (Blueprint $table): void {
            $table->text('about')->default('');
            $table->date('birth_date')->nullable();
            $table->boolean('show_birth_date')->default(false);
            $table->string('website', 500)->nullable();
            $table->uuid('avatar_key')->nullable()->unique();
        });
        Schema::create('profile_avatars', function (Blueprint $table): void {
            $table->foreignId('user_id')->primary()->constrained()->cascadeOnDelete();
            $table->text('webp');
        });
        Schema::create('revoked_browser_sessions', function (Blueprint $table): void {
            $table->string('session_hash', 64)->primary();
            $table->timestampTz('expires_at')->index();
        });
        DB::statement('CREATE INDEX forum_profile_activity ON forum_posts (user_id, published_at) WHERE hidden_at IS NULL AND published_at IS NOT NULL');
    }

    public function down(): void
    {
        DB::statement('DROP INDEX forum_profile_activity');
        Schema::dropIfExists('revoked_browser_sessions');
        Schema::dropIfExists('profile_avatars');
        Schema::table('profiles', function (Blueprint $table): void {
            $table->dropColumn(['about', 'birth_date', 'show_birth_date', 'website', 'avatar_key']);
        });
    }
};
