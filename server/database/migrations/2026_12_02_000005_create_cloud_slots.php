<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::create('cloud_slots', function (Blueprint $table): void {
            $table->uuid('id')->primary();
            $table->foreignId('user_id')->constrained()->cascadeOnDelete();
            $table->unsignedBigInteger('current_revision')->nullable();
            $table->timestampTz('updated_at');
            $table->timestampTz('deleted_at')->nullable()->index();
            $table->index(['user_id', 'updated_at', 'id']);
        });
        Schema::create('cloud_versions', function (Blueprint $table): void {
            $table->foreignUuid('slot_id')->constrained('cloud_slots')->cascadeOnDelete();
            $table->unsignedBigInteger('revision');
            $table->string('object_path', 36)->nullable();
            $table->string('sha256', 64)->nullable();
            $table->string('etag', 96);
            $table->unsignedBigInteger('bytes');
            $table->smallInteger('format')->nullable();
            $table->jsonb('metadata');
            $table->timestampTz('created_at');
            $table->primary(['slot_id', 'revision']);
            $table->index('object_path');
        });
        Schema::table('cloud_slots', function (Blueprint $table): void {
            $table->foreign(['id', 'current_revision'])->references(['slot_id', 'revision'])->on('cloud_versions');
        });
        Schema::create('cloud_operations', function (Blueprint $table): void {
            $table->foreignId('user_id')->constrained()->cascadeOnDelete();
            $table->string('operation', 100);
            $table->string('key', 128);
            $table->string('fingerprint', 64);
            $table->smallInteger('status');
            $table->jsonb('result');
            $table->timestampTz('expires_at')->index();
            $table->primary(['user_id', 'operation', 'key']);
        });
        Schema::create('upload_reservations', function (Blueprint $table): void {
            $table->foreignId('user_id')->primary()->constrained()->cascadeOnDelete();
            $table->uuid('id')->unique();
            $table->unsignedBigInteger('bytes');
            $table->timestampTz('expires_at')->index();
        });
        DB::statement("ALTER TABLE cloud_versions ADD CHECK (revision > 0 AND
            ((object_path IS NULL AND sha256 IS NULL AND format IS NULL AND bytes=0) OR
             (object_path IS NOT NULL AND sha256 IS NOT NULL AND format BETWEEN 3 AND 9 AND bytes > 48)))");
    }

    public function down(): void
    {
        Schema::table('cloud_slots', fn (Blueprint $table) => $table->dropForeign(['id', 'current_revision']));
        foreach (['upload_reservations', 'cloud_operations', 'cloud_versions', 'cloud_slots'] as $name) {
            Schema::dropIfExists($name);
        }
    }
};
