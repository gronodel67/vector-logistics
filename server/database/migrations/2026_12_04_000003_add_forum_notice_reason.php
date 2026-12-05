<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Support\Facades\DB;

return new class extends Migration
{
    public function up(): void
    {
        DB::statement('ALTER TABLE forum_outbox ADD COLUMN reason varchar(500)');
    }

    public function down(): void
    {
        DB::statement('ALTER TABLE forum_outbox DROP COLUMN reason');
    }
};
