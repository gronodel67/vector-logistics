<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::create('run_summaries', function (Blueprint $table): void {
            $table->id();
            $table->foreignId('user_id')->constrained()->cascadeOnDelete();
            $table->uuid('run_id');
            $table->string('fingerprint', 64);
            $table->string('ruleset', 32);
            $table->string('preset_id', 64);
            $table->string('scenario', 64)->nullable();
            $table->string('mode', 12);
            $table->string('result', 12);
            $table->string('difficulty', 12)->nullable();
            $table->string('display_name', 80)->nullable();
            $table->bigInteger('seed')->nullable();
            $table->unsignedBigInteger('last_tick');
            $table->unsignedInteger('day_ticks')->nullable();
            $table->bigInteger('cash')->nullable();
            $table->bigInteger('delivery_revenue')->nullable();
            $table->jsonb('summary');
            $table->timestampTz('finished_at')->nullable();
            $table->timestampTz('effective_at');
            $table->timestampTz('received_at');
            $table->unique(['user_id', 'run_id']);
            $table->index(['user_id', 'effective_at', 'id']);
            $table->index(['user_id', 'difficulty', 'result', 'effective_at']);
        });
        DB::statement("ALTER TABLE run_summaries ADD CHECK (last_tick > 0 AND result IN ('won','lost','unknown') AND mode IN ('solo','rival') AND (seed IS NULL OR seed BETWEEN 0 AND 4294967295))");
    }

    public function down(): void
    {
        Schema::dropIfExists('run_summaries');
    }
};
