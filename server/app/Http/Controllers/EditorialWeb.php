<?php

namespace App\Http\Controllers;

use App\Accounts\WebLogin;
use App\Content\Editorial;
use App\Content\Catalogue;
use App\Content\MarkdownBlocks;
use App\Models\User;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Auth;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Hash;
use Illuminate\Support\Str;
use Illuminate\Validation\Rule;
use Illuminate\Validation\ValidationException;
use PragmaRX\Google2FA\Google2FA;

final class EditorialWeb
{
    public function login(Request $request, Google2FA $totp, WebLogin $login)
    {
        $input = $request->validate([
            'email' => ['required', 'email', 'max:254'],
            'password' => ['required', 'string', 'max:128'],
            'otp' => ['required', 'regex:/^[0-9]{6}$/D'],
        ]);
        $user = User::where('email', mb_strtolower($input['email']))->first();
        if (! $user || ! Hash::check($input['password'], $user->password) || $user->closed_at ||
            ! $user->email_verified_at || $user->role === 'player' || ! $user->totp_secret) {
            throw ValidationException::withMessages(['email' => 'Проверьте данные для входа.']);
        }

        $counter = $totp->verifyKeyNewer($user->totp_secret, $input['otp'], (int) $user->totp_counter, 1);
        if ($counter === false || ! User::whereKey($user->id)->where('session_epoch', $user->session_epoch)
            ->where(fn ($query) => $query->whereNull('totp_counter')->orWhere('totp_counter', '<', $counter))
            ->update(['totp_counter' => $counter])) {
            throw ValidationException::withMessages(['otp' => 'Введите новый одноразовый код.']);
        }
        return $login->start($request, $user);
    }

    public function logout(Request $request)
    {
        if ($request->session()->has('editorial_epoch')) {
            Auth::guard('web')->logout();
            $request->session()->invalidate();
            $request->session()->regenerateToken();
        }

        return redirect()->route('editor.login');
    }

    public function index(Request $request)
    {
        $filters = $request->validate([
            'q' => ['nullable', 'string', 'max:120'], 'kind' => ['nullable', 'in:help,news'],
            'locale' => ['nullable', 'in:ru,en'], 'status' => ['nullable', 'in:draft,published,scheduled,withdrawn'],
            'revision' => ['nullable', 'integer', 'min:1'],
        ]);
        $status = "CASE WHEN p.revision_id IS NOT NULL THEN 'published' WHEN s.revision_id IS NOT NULL THEN 'scheduled'
            WHEN EXISTS (SELECT 1 FROM audit_events a WHERE a.target_id = r.id AND a.action = 'withdraw') THEN 'withdrawn' ELSE 'draft' END";
        $revisions = DB::table('content_revisions as r')->join('content_entries as e', 'e.id', '=', 'r.entry_id')
            ->leftJoin('published_locales as p', 'p.revision_id', '=', 'r.id')
            ->leftJoin('scheduled_publications as s', 's.revision_id', '=', 'r.id')
            ->select('r.id', 'r.locale', 'e.kind', 'e.key', 'p.published_at', 's.publish_at')
            ->selectRaw("r.document->>'title' as title, ($status) AS status");
        foreach (['kind' => 'e.kind', 'locale' => 'r.locale'] as $filter => $column) {
            if (isset($filters[$filter])) $revisions->where($column, $filters[$filter]);
        }
        if (isset($filters['status'])) $revisions->whereRaw("($status) = ?", [$filters['status']]);
        if (isset($filters['q'])) $revisions->whereRaw("position(lower(?) in lower(e.key || ' ' || (r.document->>'title'))) > 0", [$filters['q']]);
        $document = [];
        $editing = null;
        if (isset($filters['revision'])) {
            $editing = DB::table('content_revisions')->where('id', $filters['revision'])->first();
            abort_unless($editing, 404);
            $document = json_decode($editing->document, true, flags: JSON_THROW_ON_ERROR);
            $document['markdown'] = $editing->markdown;
        }

        return view('editor.index', [
            'revisions' => $revisions->orderByDesc('r.id')->paginate(30)->withQueryString(),
            'events' => DB::table('audit_events')->when($editing, fn ($query) => $query->where('target_id', $editing->id))->orderByDesc('id')->limit(30)->get(),
            'editing' => $editing, 'document' => $document,
        ]);
    }

    public function render(Request $request, MarkdownBlocks $parser)
    {
        $input = $request->validate([
            'markdown' => ['required', 'string', 'max:30000'],
            'candidate' => ['nullable', 'string', 'max:30000'],
            'locale' => ['required', 'in:ru,en'],
        ]);
        $blocks = $parser->parse($input['markdown']);
        if (isset($input['candidate'])) {
            return response()->json(['equivalent' => $blocks === $parser->parse($input['candidate'])]);
        }

        $html = view('content.blocks', ['nodes' => $blocks, 'locale' => $input['locale'], 'preview' => true])->render();
        return response()->json(['html' => $html, 'unsupportedLink' => MarkdownBlocks::containsUnsupportedLink($blocks)]);
    }

    public function references(Request $request, Catalogue $catalogue)
    {
        $data = $request->validate(['q' => ['required', 'string', 'min:2', 'max:100'], 'locale' => ['required', 'in:ru,en']]);
        $items = [];
        foreach (['help', 'news'] as $kind) {
            $query = $catalogue->query($kind, $data['locale'], 'm4.1', null);
            $items = [...$items, ...$catalogue->rank($query, $data['locale'], $data['q'])->limit(6)->get()->map($catalogue->summary(...))];
        }

        return response()->json(['items' => $items]);
    }

    public function draft(Request $request, Editorial $editorial)
    {
        $input = $request->validate([
            'kind' => ['required', Rule::in(['help', 'news'])],
            'key' => ['required', 'regex:/^[a-z0-9]+(?:-[a-z0-9]+)*$/D', 'max:100'],
            'locale' => ['required', Rule::in(config('online.locales'))],
            'title' => ['required', 'string', 'max:120'],
            'summary' => ['required', 'string', 'max:350'],
            'category' => ['required', 'regex:/^[a-z0-9-]+$/D', 'max:48'],
            'markdown' => ['required', 'string', 'max:30000'],
            'synonyms' => ['nullable', 'string', 'max:400'],
            'tags' => ['nullable', 'string', 'max:400'],
            'rulesets' => ['nullable', 'string', 'max:200'],
            'clientBuilds' => ['nullable', 'string', 'max:1000'],
        ]);
        if ($input['kind'] === 'news' && ! in_array($input['category'], ['updates', 'announcements'], true)) {
            throw ValidationException::withMessages(['category' => 'Укажите updates или announcements.']);
        }
        foreach (['synonyms', 'tags', 'rulesets', 'clientBuilds'] as $name) {
            $input[$name] = preg_split('/\s*,\s*/u', trim($input[$name] ?? ''), -1, PREG_SPLIT_NO_EMPTY);
        }
        if (array_diff($input['rulesets'], config('online.rulesets'))) {
            throw ValidationException::withMessages(['rulesets' => 'Неизвестная версия правил.']);
        }

        return redirect()->route('editor.preview', $editorial->draft($input, $request->user()->id));
    }

    public function preview(int $revision)
    {
        $row = DB::table('content_revisions')->where('id', $revision)->first();
        abort_unless($row, 404);

        return response()->view('content.document', ['document' => json_decode($row->document, true, flags: JSON_THROW_ON_ERROR),
            'preview' => true, 'revision' => $revision])->header('Cache-Control', 'no-store');
    }

    public function act(Request $request, Editorial $editorial, int $revision)
    {
        $input = $request->validate([
            'action' => ['required', Rule::in(['publish', 'restore', 'withdraw', 'schedule'])],
            'publishAt' => ['required_if:action,schedule', 'nullable', 'date_format:Y-m-d\TH:i', 'after:now'],
        ]);
        $editorial->act($revision, $input['action'], $request->user()->id, isset($input['publishAt']) ? $input['publishAt'].':00Z' : null);

        return redirect()->route('editor.index')->with('notice', app()->isLocale('ru') ? 'Действие сохранено.' : 'The action was saved.');
    }

    public function upload(Request $request)
    {
        $input = $request->validate([
            'image' => ['required', 'file', 'max:4096', 'mimetypes:image/jpeg,image/png,image/webp'],
            'origin' => ['required', 'string', 'max:300'],
            'alt' => [$request->expectsJson() ? 'required' : 'nullable', 'string', 'max:300'],
        ]);
        $source = $input['image']->getRealPath();
        $shape = @getimagesize($source);
        if (! $shape || ! in_array($shape[2], [IMAGETYPE_JPEG, IMAGETYPE_PNG, IMAGETYPE_WEBP], true) ||
            $shape[0] > 2560 || $shape[1] > 2560 || $shape[0] * $shape[1] > 5_000_000) {
            throw ValidationException::withMessages(['image' => 'Проверьте формат и размер изображения.']);
        }
        $image = @imagecreatefromstring(file_get_contents($source));
        if (! $image) {
            throw ValidationException::withMessages(['image' => 'Изображение повреждено.']);
        }

        $id = (string) Str::uuid();
        $directory = config('online.private_root').'/media';
        if (! is_dir($directory) && ! mkdir($directory, 0700, true) && ! is_dir($directory)) {
            abort(503);
        }
        $file = $directory.'/'.$id.'.png';
        imagesavealpha($image, true);
        if (! imagepng($image, $file)) {
            abort(503);
        }
        chmod($file, 0600);
        DB::table('media')->insert(['id' => $id, 'path' => $id.'.png', 'sha256' => hash_file('sha256', $file),
            'origin' => $input['origin'], 'author_id' => $request->user()->id, 'created_at' => now()]);

        if ($request->expectsJson()) {
            return response()->json(['reference' => 'media:'.$id, 'preview' => route('editor.media', $id)], 201);
        }
        return redirect()->route('editor.index')->with('media', 'media:'.$id);
    }
}
