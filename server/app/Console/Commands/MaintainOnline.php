<?php

namespace App\Console\Commands;

use App\Accounts\SocialPolicy;
use App\Cloud\CloudStore;
use App\Models\User;
use Carbon\CarbonImmutable;
use Illuminate\Console\Command;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Str;

final class MaintainOnline extends Command
{
    protected $signature = 'online:maintain';
    protected $description = 'Удаляет истёкшие записи и сверяет приватные объекты облака';

    public function handle(SocialPolicy $policy, CloudStore $cloud): int
    {
        $now = CarbonImmutable::now('UTC');
        DB::table('assistant_requests')->where('expires_at', '<=', $now)->delete();
        foreach (['account_codes', 'registration_invites', 'cloud_operations', 'upload_reservations', 'revoked_browser_sessions',
            'account_security_tokens', 'account_support_cases'] as $table) {
            DB::table($table)->where('expires_at', '<=', $now)->delete();
        }
        DB::table('personal_access_tokens')->where('expires_at', '<=', $now)->delete();
        DB::table('audit_events')->where('created_at', '<=', $now->subDays(180))->delete();
        User::where('closed_at', '<=', $now->subDays(30))->delete();
        foreach (DB::table('cloud_slots')->orderBy('id')->cursor() as $slot) {
            if (User::whereKey($slot->user_id)->whereNull('closed_at')->exists()) {
                try {
                    $policy->locked([$slot->user_id], function () use ($slot, $now): void {
                        $current = DB::table('cloud_slots')->where('id', $slot->id)->lockForUpdate()->first();
                        if (! $current) return;
                        if ($current->deleted_at && CarbonImmutable::parse($current->deleted_at)->lte($now->subDays(14))) {
                            DB::table('cloud_slots')->where('id', $slot->id)->delete();
                            return;
                        }
                        $versions = DB::table('cloud_versions')->where('slot_id', $slot->id);
                        $keep = (clone $versions)->where('created_at', '>', $now->subDays(30))
                            ->where('revision', '!=', $current->current_revision)->orderByDesc('revision')->limit(3)->pluck('revision');
                        $versions->whereNotIn('revision', $keep->push($current->current_revision)->all())->delete();
                    });
                } catch (\Symfony\Component\HttpKernel\Exception\NotFoundHttpException) {
                    // Account was closed while the maintenance scan was running.
                }
            }
        }

        $directory = $cloud->directory();
        $orphans = 0;
        foreach (new \DirectoryIterator($directory) as $entry) {
            if (! $entry->isFile() || $entry->isLink() || $entry->getMTime() > $now->subDay()->getTimestamp()) continue;
            $name = $entry->getFilename();
            $id = str_ends_with($name, '.part') ? substr($name, 0, -5) : $name;
            if (! Str::isUuid($id)) continue;
            if (DB::table('cloud_versions')->where('object_path', $id)->exists() ||
                DB::table('upload_reservations')->where('id', $id)->exists()) continue;
            if (@unlink($entry->getPathname())) $orphans++;
        }
        $this->info(json_encode(['cloudOrphansRemoved' => $orphans]));

        return self::SUCCESS;
    }
}
