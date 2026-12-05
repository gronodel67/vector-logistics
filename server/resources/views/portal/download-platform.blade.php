@php
    [$label, $icon, $formats] = $info;
    $releases = array_filter($available, fn ($item) => $item['platform'] === $name);
    uasort($releases, fn ($a, $b) => array_search($a['archive'], $formats, true) <=> array_search($b['archive'], $formats, true));
@endphp
@if($featured)
<article class="download-platform download-featured" data-platform="{{ $name }}">
    <header class="download-platform-heading">
        <img src="{{ \App\Support\PortalAssets::url('os-'.$icon.'.svg') }}" width="46" height="46" alt="">
        <div>
            @if($name === $detected)<p class="eyebrow">{{ $ru ? 'Ваша платформа' : 'Your platform' }}</p>@endif
            <h2>{{ $label }}</h2>
        </div>
        @if($current)<small>{{ $current['channel'] === 'closed-test' ? ($ru ? 'Тестовая сборка' : 'Test build') : ($ru ? 'Версия' : 'Version') }} {{ $current['version'] }}</small>@endif
    </header>
@else
<details class="download-platform" data-platform="{{ $name }}">
    <summary class="download-platform-heading">
        <img src="{{ \App\Support\PortalAssets::url('os-'.$icon.'.svg') }}" width="24" height="24" alt="">
        <strong>{{ $label }}</strong>
        <small>{{ $releases ? implode(' · ', array_unique(array_map(fn ($item) => strtoupper($item['archive']), $releases))) : ($ru ? 'Нет сборки' : 'No build') }}</small>
    </summary>
@endif
    <div class="download-details">
        @forelse($releases as $id => $release)
            @php($xcode = $release['archive'] === 'xcarchive.zip')
            <div class="download-file">
                <a class="button {{ $loop->first ? 'primary' : '' }}" href="{{ route('portal.artifact', $id) }}">@include('portal.icon', ['icon' => 'download']) {{ $ru ? 'Скачать' : 'Download' }} {{ $xcode ? ($ru ? 'архив Xcode' : 'Xcode archive') : strtoupper($release['archive']) }}</a>
                <span>{{ $release['architecture'] }} · {{ $release['graphics'] }} · {{ round($release['bytes'] / 1048576, 1) }} {{ $ru ? 'МиБ' : 'MiB' }}</span>
                @if($xcode)<p class="summary">{{ $ru ? 'Архив без подписи. Для установки на устройство нужен IPA, подписанный Apple Developer Team.' : 'Unsigned archive. Device installation requires an IPA signed by an Apple Developer Team.' }}</p>@endif
                <details>
                    <summary>{{ $ru ? 'Данные файла' : 'File details' }}</summary>
                    <dl class="facts">
                        <dt>Build ID</dt><dd>{{ $release['buildId'] }}</dd>
                        <dt>{{ $ru ? 'Дата' : 'Date' }}</dt><dd><time datetime="{{ $release['date'] }}">{{ $release['date'] }}</time></dd>
                        <dt>SHA-256</dt><dd><code id="hash-{{ $id }}">{{ $release['sha256'] }}</code><br>
                            <button type="button" class="button" hidden data-copy="hash-{{ $id }}" data-done="{{ $ru ? 'Скопировано' : 'Copied' }}" data-failed="{{ $ru ? 'Выделите сумму вручную' : 'Select the checksum manually' }}">{{ $ru ? 'Копировать' : 'Copy' }}</button><span role="status"></span>
                        </dd>
                    </dl>
                    <a href="{{ $release['changes'] }}">{{ $ru ? 'Что изменилось' : 'What changed' }}</a>
                </details>
            </div>
        @empty
            <p class="download-status"><strong>{{ $ru ? 'Сборка недоступна' : 'Build unavailable' }}</strong><br>{{ $ru ? 'Для этой платформы ещё нет допущенного файла.' : 'No file has been approved for this platform yet.' }}</p>
        @endforelse
        @if($name === 'windows' || $name === 'linux' || $releases)
            <details class="download-install" @if($featured && $releases) open @endif>
                <summary>{{ $ru ? 'Как установить' : 'Installation' }}</summary>
                @if($name === 'windows')
                    @if(collect($releases)->contains('archive', 'msi'))<p>{{ $ru ? 'Откройте MSI, прочитайте условия и выберите папку установки.' : 'Open the MSI, review the terms and select an installation folder.' }}</p>@endif
                    <p>{{ $ru ? 'Для ZIP распакуйте файлы в отдельную папку, затем запустите' : 'For the ZIP, extract the files to their own folder, then run' }} <code>VectorLogistics.exe</code>.</p>
                @elseif($name === 'linux')
                    @if(collect($releases)->contains('archive', 'appimage'))<p>{{ $ru ? 'Разрешите запуск AppImage в свойствах файла и откройте его. DEB и RPM установите через менеджер пакетов вашей системы.' : 'Set the AppImage as executable in its file properties and open it. Install DEB and RPM packages with your distribution’s package manager.' }}</p>@endif
                    <p>{{ $ru ? 'Для tar.gz распакуйте архив с сохранением прав, затем запустите' : 'For tar.gz, extract the archive preserving permissions, then run' }} <code>./VectorLogistics.x86_64</code>.</p>
                @elseif($name === 'macos')
                    <p>{{ $ru ? 'Откройте DMG и перенесите игру в «Программы».' : 'Open the DMG and drag the game into Applications.' }}</p>
                    @if(collect($releases)->contains('channel', 'closed-test'))<p class="summary">{{ $ru ? 'Тестовый образ без нотариализации Apple. Gatekeeper может заблокировать запуск.' : 'Apple notarization is pending for this test image. Gatekeeper may block launch.' }}</p>@endif
                @elseif($name === 'android')
                    <p>{{ $ru ? 'Откройте скачанный APK на устройстве. Android предложит утвердить установку из источника загрузки.' : 'Open the downloaded APK on the device. Android will prompt you to authorise installation from the download source.' }}</p>
                @elseif($name === 'ios')
                    @if(collect($releases)->contains('archive', 'ipa'))
                    <p>{{ $ru ? 'Установите IPA на зарегистрированном устройстве через Apple Configurator.' : 'Install the IPA on a registered device using Apple Configurator.' }}</p>
                    @else
                    <p>{{ $ru ? 'Откройте архив в Xcode Organizer для подписи и экспорта IPA.' : 'Open the archive in Xcode Organizer to sign and export an IPA.' }}</p>
                    @endif
                @endif
                <a href="/{{ $locale }}/help/first-contract">{{ $ru ? 'Первый контракт' : 'Your first contract' }}</a>
            </details>
        @endif
    </div>
@if($featured)</article>@else</details>@endif
