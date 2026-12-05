<?php

use App\Forum\ForumAccess;
use App\Forum\ForumCatalog;
use App\Forum\ForumChanges;
use App\Forum\ForumInbox;
use App\Forum\ForumReputation;
use App\Models\User;
use Illuminate\Support\Facades\Artisan;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Schedule;

Artisan::command('forum:init', function (ForumCatalog $catalog): void {
    $catalog->initialize();
    $this->info('Форумные справочники готовы.');
});

Artisan::command('forum:maintain', function (ForumInbox $inbox): void {
    $this->info((string) $inbox->maintain());
});

Artisan::command('forum:reputation-rebuild', function (ForumReputation $reputation): void {
    $this->info((string) $reputation->rebuild());
});

Artisan::command('forum:staff {actor} {subject} {scope} {action=grant}', function (): int {
    $actor = (int) $this->argument('actor');
    $subject = (int) $this->argument('subject');
    $scope = $this->argument('scope') === 'global' ? null : $this->argument('scope');
    $action = $this->argument('action');
    $ok = DB::transaction(function () use ($actor, $subject, $scope, $action): bool {
        DB::statement('LOCK TABLE forum_staff_grants IN SHARE ROW EXCLUSIVE MODE');
        $users = User::whereIn('id', [$actor, $subject])->orderBy('id')->lockForUpdate()->get()->keyBy('id');
        $admin = $users->get($actor);
        $target = $users->get($subject);
        if (! $admin || ! $target || ! ForumAccess::validStaff($admin) || $admin->role !== 'admin' ||
            ! in_array($action, ['grant','revoke'], true) || ($scope !== null && ! DB::table('forum_categories')->where('key', $scope)->exists())) {
            return false;
        }
        $global = DB::table('forum_staff_grants as g')->join('users as u','u.id','=','g.user_id')
            ->whereNull('g.category')->whereNull('g.revoked_at')->whereNull('u.closed_at')->whereNotNull('u.totp_secret')->where('u.role','admin')->count();
        $bootstrap = $global === 0 && $actor === $subject && $scope === null && $action === 'grant';
        if (! $bootstrap && ! ForumAccess::staff($admin)) {
            return false;
        }
        $key = ['user_id' => $subject, 'category' => $scope];
        if ($action === 'grant') {
            if (! ForumAccess::validStaff($target) || ($scope === null && $target->role !== 'admin')) {
                return false;
            }
            $changed = DB::table('forum_staff_grants')->insertOrIgnore($key);
        } else {
            if ($actor === $subject && $scope === null && $global <= 1) {
                return false;
            }
            $changed = DB::table('forum_staff_grants')->where($key)->whereNull('revoked_at')->update(['revoked_at' => now()]);
        }
        if ($changed) {
            ForumChanges::audit($actor, 'staff_'.$action, $subject, $scope, $bootstrap ? 'bootstrap' : 'local CLI',
                ['active' => $action === 'revoke'], ['active' => $action === 'grant']);
        }
        return true;
    }, 4);
    if (! $ok) {
        $this->error('Назначение недоступно для указанного актёра, сотрудника или раздела.');
        return 1;
    }
    return 0;
});

Schedule::command('forum:maintain')->everyFifteenSeconds()->withoutOverlapping()->when(fn () => config('online.features.forum'));
