<?php

namespace App\Http\Controllers;

use App\Accounts\SocialPolicy;
use App\Assistant\ChatProvider;
use App\Assistant\Sources;
use App\Content\Editorial;
use App\Http\ApiErrors;
use App\Jobs\AnswerHelpQuestion;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Crypt;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Str;
use Illuminate\Validation\Rule;

final class AssistantApi
{
    public function __construct(private SocialPolicy $policy, private ChatProvider $provider, private Sources $sources) {}

    public function create(Request $request)
    {
        $limit = min(1000, config('online.ai.max_input'));
        $input = $request->validate([
            'clientRequestId' => ['required', 'uuid'], 'consentVersion' => ['required', 'integer', 'in:1'],
            'question' => ['required', 'string', 'min:2', 'max:'.$limit],
            'ruleset' => ['required', Rule::in(config('online.rulesets'))],
            'clientBuild' => ['nullable', 'regex:/^[A-Za-z0-9._-]{1,90}$/D'],
            'articleKey' => ['nullable', 'regex:/^[a-z0-9-]{1,100}$/D'],
            'objectType' => ['nullable', 'regex:/^[A-Za-z][A-Za-z0-9-]{0,40}$/D'],
            'turns' => ['sometimes', 'array', 'max:4'],
            'turns.*' => ['array:role,text'],
            'turns.*.role' => ['required', 'in:user,assistant'],
            'turns.*.text' => ['required', 'string', 'max:400'],
        ]);
        foreach (array_merge([$input['question']], array_column($input['turns'] ?? [], 'text')) as $text) {
            if (preg_match('/[\w.%+-]+@[\w.-]+\.[a-z]{2,}|(?:\d+\|[A-Za-z0-9]{20,}|sk-[A-Za-z0-9_-]{16,}|Bearer\s+[A-Za-z0-9_.-]{16,})/iu', $text)) {
                throw new ApiErrors(422, 'assistant_private_text');
            }
        }
        $locale = app()->getLocale();
        $user = (int) $request->user()->id;
        $references = $this->sources->find($input['question'], $locale, $input['ruleset'], $input['clientBuild'] ?? null, $input['articleKey'] ?? null);
        $providerInput = [
            'locale' => $locale, 'ruleset' => $input['ruleset'], 'question' => $input['question'],
            'openArticle' => $input['articleKey'] ?? null, 'objectType' => $input['objectType'] ?? null,
            'turns' => $input['turns'] ?? [],
        ];
        $fingerprint = hash('sha256', Editorial::encode($providerInput));
        $state = $references !== [] && $this->provider->configured(! config('online.ai.dedicated_worker')) ? 'queued' : 'search_only';

        return $this->policy->locked([$user], function () use ($user, $input, $providerInput, $references, $fingerprint, $state) {
            $previous = DB::table('assistant_requests')->where(['user_id' => $user, 'client_id' => $input['clientRequestId']])->first();
            if ($previous) {
                if (! hash_equals($previous->fingerprint, $fingerprint)) throw new ApiErrors(409, 'assistant_request_conflict');
                return response()->json(['id' => $previous->id, 'state' => $previous->state], 202);
            }
            $id = (string) Str::uuid();
            DB::table('consents')->updateOrInsert(['user_id' => $user, 'purpose' => 'assistant'],
                ['version' => 1, 'granted' => true, 'changed_at' => now()]);
            DB::table('assistant_requests')->insert([
                'id' => $id, 'user_id' => $user, 'client_id' => $input['clientRequestId'], 'fingerprint' => $fingerprint,
                'state' => $state, 'input' => $state === 'queued' ? Crypt::encrypt($providerInput + ['references' => $references]) : null,
                'result' => Crypt::encrypt(['answer' => null, 'sources' => $this->sources->links($references)]),
                'created_at' => now(), 'expires_at' => now()->addMinutes(59),
            ]);
            if ($state === 'queued') AnswerHelpQuestion::dispatch($id)->onQueue('assistant')->afterCommit();

            return response()->json(['id' => $id, 'state' => $state], 202);
        });
    }

    public function show(Request $request, string $id)
    {
        $row = $this->own($request, $id)->first();
        abort_unless($row, 404);
        $value = Crypt::decrypt($row->result);
        $revisions = DB::table('published_locales')->whereIn('revision_id', array_column($value['sources'], 'revision'))->pluck('revision_id')->all();
        $sources = array_values(array_filter($value['sources'], fn ($entry) => in_array($entry['revision'], $revisions, true)));
        if ($row->state === 'answered' && count($sources) !== count($value['sources'])) {
            return response()->json(['id' => $row->id, 'state' => 'search_only', 'answer' => null, 'sources' => $sources]);
        }

        return response()->json(['id' => $row->id, 'state' => $row->state, 'answer' => $value['answer'], 'sources' => $sources]);
    }

    public function cancel(Request $request, string $id)
    {
        $query = $this->own($request, $id);
        abort_unless($query->exists(), 404);
        $query->whereIn('state', ['queued', 'running'])->update(['state' => 'cancelled', 'input' => null]);

        return response()->noContent();
    }

    private function own(Request $request, string $id)
    {
        return DB::table('assistant_requests')->where(['id' => $id, 'user_id' => $request->user()->id])->where('expires_at', '>', now());
    }
}
