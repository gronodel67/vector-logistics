<section class="panel" id="sessions">
    <h2>{{ __('profile.devices') }}</h2>
    <h3>{{ __('profile.browsers') }}</h3>
    @forelse($browserDevices as $device)
        @include('account.device', ['device' => $device, 'action' => '/account/sessions/browser/'.$device['id']])
    @empty
        <p>{{ __('profile.empty') }}</p>
    @endforelse
    <h3>{{ __('profile.games') }}</h3>
    @forelse($devices as $device)
        @include('account.device', ['device' => $device, 'action' => '/account/sessions/'.$device['id']])
    @empty
        <p>{{ __('profile.empty') }}</p>
    @endforelse
    <form class="form-grid device-all" method="post" action="/account/sessions/all">
        @csrf
        <label class="check"><input type="checkbox" name="confirm" value="1" required> {{ __('profile.sign_out_all_confirm') }}</label>
        <button class="button">{{ __('profile.sign_out_all') }}</button>
    </form>
</section>
