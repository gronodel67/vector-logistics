<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::table('users', function (Blueprint $table): void {
            $table->string('recovery_email', 254)->nullable();
        });
        Schema::create('account_security_tokens', function (Blueprint $table): void {
            $table->uuid('id')->primary();
            $table->foreignId('user_id')->constrained()->cascadeOnDelete();
            $table->string('purpose', 24);
            $table->string('secret_hash', 64)->unique();
            $table->text('payload');
            $table->unsignedBigInteger('epoch');
            $table->unsignedSmallInteger('attempts')->default(0);
            $table->timestampTz('expires_at')->index();
            $table->index(['user_id', 'purpose']);
        });
        Schema::create('account_recovery_codes', function (Blueprint $table): void {
            $table->foreignId('user_id')->constrained()->cascadeOnDelete();
            $table->string('code_hash', 64);
            $table->primary(['user_id', 'code_hash']);
        });
        Schema::create('account_support_cases', function (Blueprint $table): void {
            $table->uuid('id')->primary();
            $table->foreignId('user_id')->nullable()->constrained()->nullOnDelete();
            $table->foreignId('reviewer_id')->nullable()->constrained('users')->nullOnDelete();
            $table->text('details');
            $table->string('access_hash', 64)->unique();
            $table->string('state', 24)->index();
            $table->unsignedBigInteger('account_epoch')->nullable();
            $table->timestampTz('created_at');
            $table->timestampTz('updated_at');
            $table->timestampTz('expires_at')->index();
        });
    }

    public function down(): void
    {
        Schema::dropIfExists('account_support_cases');
        Schema::dropIfExists('account_recovery_codes');
        Schema::dropIfExists('account_security_tokens');
        Schema::table('users', fn (Blueprint $table) => $table->dropColumn('recovery_email'));
    }
};
