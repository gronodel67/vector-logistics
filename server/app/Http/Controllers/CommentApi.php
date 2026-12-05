<?php

namespace App\Http\Controllers;

use App\Accounts\SocialPolicy;
use Carbon\CarbonImmutable;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\DB;

final class CommentApi
{
    public function __construct(private SocialPolicy $policy) {}

    public function index(Request $request, string $id, bool $portal = false)
    {
        $viewer = (int) $request->user()->id;
        $wall = $this->policy->participant($id);
        abort_unless($this->policy->canView($viewer, $wall, $wall->profile_visibility), 404);
        $query = $this->policy->unblocked(DB::table('profile_comments as c')
            ->join('users as u', 'u.id', '=', 'c.author_id')->join('profiles as p', 'p.user_id', '=', 'c.author_id'),
            $viewer, 'c.author_id');
        $canWrite = $this->policy->canWrite($viewer, $wall);
        $page = $query->where('c.wall_id', $wall->user_id)->whereNull('c.hidden_at')->whereNull('u.closed_at')
            ->select('c.id as comment_id', 'c.body', 'c.revision', 'c.created_at as comment_date', 'c.author_id',
                'p.id', 'p.handle', 'p.avatar', 'p.display_name', 'p.avatar_key')
            ->orderByDesc('comment_date')->orderByDesc('comment_id')->cursorPaginate(20);
        $items = $page->getCollection()->map(fn ($row) => [
            'id' => $row->comment_id, 'author' => SocialPolicy::card($row, $portal), 'body' => $row->body,
            'revision' => $row->revision, 'createdAt' => CarbonImmutable::parse($row->comment_date)->utc()->toIso8601ZuluString(),
            'canEdit' => $viewer === (int) $row->author_id && $canWrite,
            'canHide' => $viewer === (int) $wall->user_id && $viewer !== (int) $row->author_id,
        ]);

        return response()->json(['items' => $items, 'nextCursor' => $page->nextCursor()?->encode()]);
    }

    public function create(Request $request, string $id)
    {
        $body = $request->validate(['body' => ['required', ...$this->bodyRules()]])['body'];
        $viewer = (int) $request->user()->id;
        $owner = (int) $this->policy->participant($id)->user_id;

        return $this->policy->locked([$viewer, $owner], function () use ($id, $viewer, $owner, $body) {
            $wall = $this->policy->participant($id);
            abort_unless($this->policy->canView($viewer, $wall, $wall->profile_visibility), 404);
            abort_unless($this->policy->canWrite($viewer, $wall), 403);
            $comment = DB::table('profile_comments')->insertGetId([
                'wall_id' => $owner, 'author_id' => $viewer, 'body' => $body,
                'created_at' => now(), 'updated_at' => now(),
            ]);

            return response()->json(['id' => $comment, 'revision' => 1], 201);
        });
    }

    public function update(Request $request, int $id)
    {
        $input = $request->validate([
            'body' => ['required_without:hidden', ...$this->bodyRules()],
            'hidden' => ['sometimes', 'boolean'],
        ]);
        $viewer = (int) $request->user()->id;

        return $this->withComment($viewer, $id, function ($comment, $wall) use ($id, $input, $viewer) {
            $data = ['revision' => $comment->revision + 1, 'updated_at' => now()];
            if (array_key_exists('hidden', $input)) {
                abort_unless($viewer === (int) $comment->wall_id && ! array_key_exists('body', $input), 404);
                $data['hidden_at'] = $input['hidden'] ? now() : null;
            } else {
                abort_unless($viewer === (int) $comment->author_id && ! $comment->hidden_at &&
                    $this->policy->canWrite($viewer, $wall), 404);
                $data['body'] = $input['body'];
            }
            DB::table('profile_comments')->where('id', $id)->update($data);

            return response()->json(['id' => $id, 'revision' => $data['revision']]);
        });
    }

    public function delete(Request $request, int $id)
    {
        $viewer = (int) $request->user()->id;

        return $this->withComment($viewer, $id, function ($comment) use ($id, $viewer) {
            abort_unless(in_array($viewer, [(int) $comment->wall_id, (int) $comment->author_id], true), 404);
            DB::table('profile_comments')->where('id', $id)->delete();

            return response()->noContent();
        });
    }

    public function report(Request $request, int $id)
    {
        $viewer = (int) $request->user()->id;
        $reason = $request->validate(['reason' => ['required', 'in:spam,harassment,privacy,other']])['reason'];

        return $this->withComment($viewer, $id, function ($comment) use ($id, $viewer, $reason) {
            abort_if($comment->hidden_at || $viewer === (int) $comment->author_id, 404);
            DB::table('comment_reports')->insertOrIgnore([
                'comment_id' => $id, 'reporter_id' => $viewer, 'revision' => $comment->revision,
                'reason' => $reason, 'snapshot' => $comment->body, 'created_at' => now(),
            ]);

            return response()->json(['status' => 'accepted'], 202);
        });
    }

    private function withComment(int $viewer, int $id, callable $work)
    {
        $initial = DB::table('profile_comments')->where('id', $id)->first();
        abort_unless($initial, 404);

        return $this->policy->locked([$viewer, $initial->wall_id, $initial->author_id], function () use ($viewer, $id, $work) {
            $comment = DB::table('profile_comments')->where('id', $id)->lockForUpdate()->first();
            abort_unless($comment, 404);
            $wall = $this->policy->players()->where('p.user_id', $comment->wall_id)->first();
            abort_unless($wall && $this->policy->canView($viewer, $wall, $wall->profile_visibility) &&
                ! $this->policy->blocked($viewer, $comment->author_id), 404);

            return $work($comment, $wall);
        });
    }

    private function bodyRules(): array
    {
        return ['string', 'min:1', 'max:500', 'regex:/^[^\x00-\x08\x0B\x0C\x0E-\x1F\x7F]+$/uD'];
    }
}
