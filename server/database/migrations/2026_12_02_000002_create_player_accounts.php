<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::create('profiles', function (Blueprint $table): void {
            $table->foreignId('user_id')->primary()->constrained()->cascadeOnDelete();
            $table->uuid('id')->unique();
            $table->string('handle', 24)->unique();
            $table->string('display_name', 32);
            $table->string('bio', 160)->default('');
            $table->smallInteger('avatar')->default(0);
            $table->string('profile_visibility', 8)->default('private');
            $table->string('statistics_visibility', 8)->default('private');
            $table->boolean('searchable')->default(false);
            $table->string('comment_access', 8)->default('owner');
        });
        Schema::create('account_codes', function (Blueprint $table): void {
            $table->foreignId('user_id')->constrained()->cascadeOnDelete();
            $table->string('purpose', 12);
            $table->string('hash', 64)->unique();
            $table->timestampTz('issued_at');
            $table->timestampTz('expires_at')->index();
            $table->primary(['user_id', 'purpose']);
        });
        Schema::create('registration_invites', function (Blueprint $table): void {
            $table->string('hash', 64)->primary();
            $table->string('email', 254);
            $table->timestampTz('expires_at')->index();
            $table->timestampTz('used_at')->nullable();
        });
        Schema::create('account_deletions', function (Blueprint $table): void {
            $table->unsignedBigInteger('user_id')->primary();
            $table->timestampTz('requested_at')->index();
        });
        Schema::create('consents', function (Blueprint $table): void {
            $table->foreignId('user_id')->constrained()->cascadeOnDelete();
            $table->string('purpose', 24);
            $table->integer('version');
            $table->boolean('granted');
            $table->timestampTz('changed_at');
            $table->primary(['user_id', 'purpose']);
        });

        DB::statement("ALTER TABLE users ADD CHECK (email = lower(email))");
        DB::statement("ALTER TABLE profiles ADD CHECK (handle ~ '^[a-z0-9_]{3,24}$')");
        DB::statement("ALTER TABLE profiles ADD CHECK (profile_visibility IN ('private','friends','players') AND statistics_visibility IN ('private','friends','players'))");
        DB::statement("ALTER TABLE profiles ADD CHECK (comment_access IN ('owner','friends') AND avatar BETWEEN 0 AND 7)");
        DB::statement("CREATE INDEX profile_search_name ON profiles (lower(display_name) text_pattern_ops) WHERE searchable");
        DB::statement("ALTER TABLE account_codes ADD CHECK (purpose IN ('verify','reset') AND expires_at > issued_at)");
    }

    public function down(): void
    {
        foreach (['consents', 'account_deletions', 'registration_invites', 'account_codes', 'profiles'] as $name) {
            Schema::dropIfExists($name);
        }
        DB::statement('ALTER TABLE users DROP CONSTRAINT IF EXISTS users_email_check');
    }
};
