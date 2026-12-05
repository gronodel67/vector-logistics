<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::create('assistant_requests', function (Blueprint $table): void {
            $table->uuid('id')->primary();
            $table->foreignId('user_id')->constrained()->cascadeOnDelete();
            $table->uuid('client_id');
            $table->string('fingerprint', 64);
            $table->string('state', 12);
            $table->text('input')->nullable();
            $table->text('result');
            $table->timestampTz('created_at');
            $table->timestampTz('expires_at')->index();
            $table->unique(['user_id', 'client_id']);
            $table->index(['state', 'expires_at']);
        });
        Schema::create('assistant_usage', function (Blueprint $table): void {
            $table->uuid('request_id')->primary();
            $table->foreignId('user_id')->constrained()->cascadeOnDelete();
            $table->date('day')->index();
            $table->unsignedInteger('tokens');
            $table->unsignedBigInteger('cost_micros');
            $table->index(['user_id', 'day']);
        });
        DB::statement("ALTER TABLE assistant_requests ADD CHECK (state IN ('queued','running','answered','search_only','failed','cancelled'))");
    }

    public function down(): void
    {
        Schema::dropIfExists('assistant_usage');
        Schema::dropIfExists('assistant_requests');
    }
};
