<?php

namespace App\Http\Controllers;

use App\Accounts\AccountService;
use App\Accounts\SocialPolicy;
use App\Http\ApiErrors;
use Carbon\CarbonImmutable;
use Illuminate\Database\Query\Builder;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\DB;

final class SocialApi
{
    public function __construct(private SocialPolicy $policy, private AccountService $accounts) {}

    public function updateProfile(Request $request)
    {
        $data = $request->validate([
            'displayName' => ['sometimes', 'required', 'string', 'max:32', 'regex:/^[\p{Latin}\p{Cyrillic}\p{M}0-9 ._-]+$/uD'],
            'bio' => ['sometimes', 'nullable', 'string', 'max:160', 'regex:/^[^\p{C}]*$/uD'],
            'avatar' => ['sometimes', 'integer', 'between:0,7'],
            'profileVisibility' => ['sometimes', 'in:private,friends,players'],
            'statisticsVisibility' => ['sometimes', 'in:private,friends,players'],
            'searchable' => ['sometimes', 'boolean'],
            'commentAccess' => ['sometimes', 'in:owner,friends'],
        ]);
        $columns = [];
        foreach ($data as $key => $value) {
            $columns[\Illuminate\Support\Str::snake($key)] = match ($key) {
                'displayName', 'bio' => AccountService::text($value ?? ''),
                default => $value,
            };
        }
        if ($columns !== []) {
            $this->policy->locked([$request->user()->id], fn () => DB::table('profiles')->where('user_id', $request->user()->id)->update($columns));
        }

        return response()->json($this->accounts->view($request->user())['profile']);
    }

    public function profile(Request $request, string $handle)
    {
        $profile = $this->policy->byHandle($handle);
        $viewer = (int) $request->user()->id;
        abort_unless($this->policy->canView($viewer, $profile, $profile->profile_visibility), 404);

        return response()->json(SocialPolicy::card($profile) + ['bio' => $profile->bio,
            'canWrite' => $this->policy->canWrite($viewer, $profile),
            'canSeeStatistics' => $this->policy->canView($viewer, $profile, $profile->statistics_visibility)]);
    }

    public function players(Request $request, bool $portal = false)
    {
        $input = $request->validate(['q' => ['required', 'string', 'min:3', 'max:32']]);
        $query = mb_strtolower(AccountService::text($input['q']));
        $prefix = strtr($query, ['!' => '!!', '%' => '!%', '_' => '!_']).'%';
        $viewer = (int) $request->user()->id;
        $results = $this->policy->unblocked($this->policy->players(), $viewer, 'p.user_id')
            ->where('p.user_id', '!=', $viewer)->where('p.searchable', true)
            ->where(fn (Builder $q) => $q->where('p.handle', ltrim($query, '@'))
                ->orWhereRaw("lower(p.display_name) LIKE ? ESCAPE '!'", [$prefix]))
            ->orderBy('p.handle')->limit(20)->get()->map(fn ($row) => SocialPolicy::card($row, $portal));

        return response()->json(['items' => $results]);
    }

    public function addFriend(Request $request)
    {
        $data = $request->validate(['handle' => ['required', 'regex:/^[a-z0-9_]{3,24}$/iD']]);
        $viewer = (int) $request->user()->id;
        $target = $this->policy->byHandle($data['handle']);
        $other = (int) $target->user_id;
        if ($viewer === $other) {
            throw new ApiErrors(422, 'self_request');
        }

        return $this->policy->locked([$viewer, $other], function () use ($viewer, $other) {
            abort_if($this->policy->blocked($viewer, $other), 404);
            $keys = $this->policy->pair($viewer, $other);
            $query = DB::table('friendships')->where($keys);
            $relation = $query->first();
            if ($relation?->state === 'accepted') {
                throw new ApiErrors(409, 'already_friends');
            }
            if ($relation?->state === 'pending' && CarbonImmutable::parse($relation->requested_at)->gt(now()->subDays(30))) {
                if ((int) $relation->initiator_id === $viewer) {
                    return response()->json(['id' => $relation->id, 'state' => 'outbound']);
                }
                throw new ApiErrors(409, 'friend_request_inbound', ['id' => $relation->id]);
            }
            if ($relation?->state === 'declined' && CarbonImmutable::parse($relation->changed_at)->gt(now()->subDay())) {
                throw new ApiErrors(409, 'friend_request_cooldown');
            }
            $values = ['state' => 'pending', 'initiator_id' => $viewer, 'requested_at' => now(), 'changed_at' => now()];
            if ($relation) {
                $query->update($values);
                $id = $relation->id;
            } else {
                $id = DB::table('friendships')->insertGetId($keys + $values);
            }

            return response()->json(['id' => $id, 'state' => 'outbound'], 201);
        });
    }

    public function friends(Request $request, bool $portal = false)
    {
        $state = $request->validate(['state' => ['nullable', 'in:accepted,inbound,outbound']])['state'] ?? 'accepted';
        $viewer = (int) $request->user()->id;
        $query = $this->policy->unblocked($this->policy->players(), $viewer, 'p.user_id')
            ->join('friendships as f', function ($join) use ($viewer) {
                $join->where(fn ($pair) => $pair->on('f.low_id', '=', 'p.user_id')->where('f.high_id', $viewer))
                    ->orWhere(fn ($pair) => $pair->on('f.high_id', '=', 'p.user_id')->where('f.low_id', $viewer));
            })
            ->where('f.state', $state === 'accepted' ? 'accepted' : 'pending');
        if ($state !== 'accepted') {
            $query->where('f.initiator_id', $state === 'outbound' ? '=' : '!=', $viewer)
                ->where('f.requested_at', '>', now()->subDays(30));
        }
        $page = $query->addSelect('f.id as relation_id')->orderByDesc('relation_id')->cursorPaginate(20);

        return response()->json(['items' => $page->getCollection()->map(
            fn ($row) => ['id' => $row->relation_id, 'state' => $state, 'player' => SocialPolicy::card($row, $portal)]
        ), 'nextCursor' => $page->nextCursor()?->encode()]);
    }

    public function action(Request $request, int $id, string $action)
    {
        $viewer = (int) $request->user()->id;
        $initial = $this->ownRelation($viewer, $id);

        return $this->policy->locked([$initial->low_id, $initial->high_id], function () use ($viewer, $id, $action) {
            $relation = $this->ownRelation($viewer, $id);
            $query = DB::table('friendships')->where('id', $id);
            abort_if($this->policy->blocked($relation->low_id, $relation->high_id), 404);
            if ($action === 'remove') {
                abort_unless($relation->state === 'accepted', 404);
                $query->delete();
            } else {
                abort_unless($relation->state === 'pending' && CarbonImmutable::parse($relation->requested_at)->gt(now()->subDays(30)), 404);
                $sender = (int) $relation->initiator_id === $viewer;
                abort_unless($sender === ($action === 'cancel'), 404);
                if ($action === 'cancel') {
                    $query->delete();
                } else {
                    $query->update(['state' => $action === 'accept' ? 'accepted' : 'declined', 'changed_at' => now()]);
                }
            }

            return response()->noContent();
        });
    }

    public function removeFriend(Request $request, int $id)
    {
        return $this->action($request, $id, 'remove');
    }

    public function blocks(Request $request, bool $portal = false)
    {
        $rows = $this->policy->players()->join('blocks as b', 'b.blocked_id', '=', 'p.user_id')
            ->where('b.blocker_id', $request->user()->id)->orderBy('p.handle')->limit(50)->get();

        return response()->json(['items' => $rows->map(fn ($row) => SocialPolicy::card($row, $portal))]);
    }

    public function block(Request $request)
    {
        $data = $request->validate(['handle' => ['required', 'regex:/^[a-z0-9_]{3,24}$/iD']]);
        $viewer = (int) $request->user()->id;
        $other = (int) $this->policy->byHandle($data['handle'])->user_id;
        abort_if($viewer === $other, 422);
        $this->policy->locked([$viewer, $other], function () use ($viewer, $other) {
            DB::table('blocks')->insertOrIgnore(['blocker_id' => $viewer, 'blocked_id' => $other, 'created_at' => now()]);
            DB::table('friendships')->where($this->policy->pair($viewer, $other))->delete();
        });

        return response()->noContent();
    }

    public function unblock(Request $request, string $id)
    {
        $viewer = (int) $request->user()->id;
        $other = (int) $this->policy->participant($id)->user_id;
        $this->policy->locked([$viewer, $other], fn () => DB::table('blocks')->where(['blocker_id' => $viewer, 'blocked_id' => $other])->delete());

        return response()->noContent();
    }

    private function ownRelation(int $viewer, int $id): object
    {
        $relation = DB::table('friendships')->where('id', $id)
            ->where(fn ($q) => $q->where('low_id', $viewer)->orWhere('high_id', $viewer))->first();
        abort_unless($relation, 404);

        return $relation;
    }
}
