<?php

namespace App\Http\Controllers;

use Illuminate\Http\Request;
use Illuminate\Support\Facades\DB;

final class ModerationWeb
{
    public function index()
    {
        $reports = DB::table('comment_reports')->whereNull('resolved_at')->orderBy('id')->paginate(30);

        return response()->view('editor.reports', compact('reports'))->header('Cache-Control', 'no-store');
    }

    public function resolve(Request $request, int $id)
    {
        $action = $request->validate(['action' => ['required', 'in:hide,dismiss']])['action'];
        DB::transaction(function () use ($request, $id, $action) {
            $report = DB::table('comment_reports')->where('id', $id)->whereNull('resolved_at')->lockForUpdate()->first();
            abort_unless($report, 404);
            if ($action === 'hide') {
                DB::table('profile_comments')->where('id', $report->comment_id)->update([
                    'hidden_at' => now(), 'updated_at' => now(), 'revision' => DB::raw('revision + 1'),
                ]);
            }
            DB::table('comment_reports')->where('id', $id)->update(['resolved_at' => now()]);
            DB::table('audit_events')->insert([
                'actor_id' => $request->user()->id, 'target_id' => $id, 'action' => 'report_'.$action, 'created_at' => now(),
            ]);
        }, 3);

        return redirect('/admin/reports')->with('notice', app()->isLocale('ru') ? 'Жалоба обработана.' : 'The report was resolved.');
    }
}
