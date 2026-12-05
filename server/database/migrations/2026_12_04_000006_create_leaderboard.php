<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::create('leaderboard_boards', function (Blueprint $table): void {
            $table->string('id', 48)->primary();
            $table->string('difficulty', 8);
            $table->integer('formula_version');
            $table->string('ruleset', 16);
            $table->integer('day_ticks');
            $table->boolean('active')->default(false);
        });
        DB::statement('CREATE UNIQUE INDEX leaderboard_active_difficulty ON leaderboard_boards (difficulty) WHERE active');
        Schema::create('leaderboard_challenges', function (Blueprint $table): void {
            $table->string('id', 64)->primary();
            $table->string('board_id', 48)->references('id')->on('leaderboard_boards');
            $table->bigInteger('seed');
            $table->string('preset_id', 32);
            $table->integer('generator');
            $table->string('strategy', 32);
            $table->integer('journal_version');
            $table->string('config_hash', 64);
            $table->string('initial_hash', 64);
            $table->string('product', 32);
            $table->integer('quantity');
            $table->integer('deadline_ticks');
            $table->unique(['board_id', 'seed']);
        });
        Schema::create('leaderboard_attempts', function (Blueprint $table): void {
            $table->uuid('id')->primary();
            $table->foreignId('user_id')->constrained()->cascadeOnDelete();
            $table->string('challenge_id', 64)->references('id')->on('leaderboard_challenges');
            $table->string('config_hash', 64);
            $table->string('state', 16);
            $table->integer('consent_version');
            $table->timestampTz('issued_at');
            $table->timestampTz('expires_at');
            $table->timestampTz('accepted_at')->nullable();
            $table->string('request_key', 36)->nullable();
            $table->string('replay_hash', 64)->nullable();
            $table->string('reason', 48)->nullable();
            $table->uuid('lease_id')->nullable();
            $table->timestampTz('lease_until')->nullable();
            $table->integer('checks')->default(0);
            $table->index(['user_id', 'state']);
            $table->index(['state', 'accepted_at']);
            $table->index(['state', 'expires_at']);
            $table->unique(['user_id', 'request_key']);
        });
        DB::statement("CREATE UNIQUE INDEX leaderboard_one_start ON leaderboard_attempts (user_id) WHERE state = 'issued'");
        Schema::create('leaderboard_replays', function (Blueprint $table): void {
            $table->uuid('attempt_id')->primary()->references('id')->on('leaderboard_attempts')->cascadeOnDelete();
            $table->text('encoded');
        });
        Schema::create('leaderboard_verified_runs', function (Blueprint $table): void {
            $table->uuid('attempt_id')->primary()->references('id')->on('leaderboard_attempts')->cascadeOnDelete();
            $table->boolean('won');
            $table->boolean('eligible')->default(true);
            $table->integer('terminal_tick');
            $table->string('product', 32);
            $table->bigInteger('delivered');
            $table->bigInteger('revenue');
            $table->string('final_hash', 64);
            $table->string('validator', 80);
            $table->timestampTz('verified_at');
        });
        Schema::create('leaderboard_entries', function (Blueprint $table): void {
            $table->string('board_id', 48)->references('id')->on('leaderboard_boards');
            $table->foreignId('user_id')->constrained()->cascadeOnDelete();
            $table->uuid('public_profile_id')->references('id')->on('profiles')->cascadeOnDelete();
            $table->integer('wins');
            $table->integer('best_ticks');
            $table->bigInteger('machine_parts');
            $table->bigInteger('furniture');
            $table->bigInteger('industrial_chemicals');
            $table->bigInteger('revenue');
            $table->primary(['board_id', 'user_id']);
        });
        DB::statement('CREATE INDEX leaderboard_entry_order ON leaderboard_entries (board_id, wins DESC, best_ticks, public_profile_id)');
        Schema::create('leaderboard_decisions', function (Blueprint $table): void {
            $table->id();
            $table->uuid('attempt_id')->references('id')->on('leaderboard_attempts')->cascadeOnDelete();
            $table->foreignId('operator_id')->nullable()->constrained('users')->nullOnDelete();
            $table->boolean('eligible');
            $table->string('reason', 160);
            $table->timestampTz('created_at');
        });

        $catalog = json_decode(file_get_contents(database_path('leaderboard-v1.json')), true, flags: JSON_THROW_ON_ERROR);
        DB::table('leaderboard_boards')->insert($catalog['boards']);
        DB::table('leaderboard_challenges')->insert($catalog['challenges']);
    }

    public function down(): void
    {
        foreach (['decisions', 'entries', 'verified_runs', 'replays', 'attempts', 'challenges', 'boards'] as $name) {
            Schema::dropIfExists('leaderboard_'.$name);
        }
    }
};
