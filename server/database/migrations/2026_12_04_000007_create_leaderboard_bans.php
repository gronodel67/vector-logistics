<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::create('leaderboard_bans', function (Blueprint $table): void {
            $table->id();
            $table->foreignId('user_id')->constrained('users')->cascadeOnDelete();
            $table->foreignId('operator_id')->nullable()->constrained('users')->nullOnDelete();
            $table->string('reason', 160);
            $table->timestampTz('created_at');
            $table->timestampTz('lifted_at')->nullable();
            $table->foreignId('lifted_by')->nullable()->constrained('users')->nullOnDelete();
            $table->string('lift_reason', 160)->nullable();
            $table->index(['user_id', 'id']);
        });
        DB::statement('CREATE UNIQUE INDEX leaderboard_active_ban ON leaderboard_bans (user_id) WHERE lifted_at IS NULL');
    }

    public function down(): void
    {
        Schema::dropIfExists('leaderboard_bans');
    }
};
