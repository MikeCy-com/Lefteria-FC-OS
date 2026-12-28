"""Verify the approved intro's identity, target isolation and optional debug packages."""
import hashlib
from pathlib import Path
import sys
import xml.etree.ElementTree as ET
import zipfile

root = Path(__file__).resolve().parents[1]
clip = root.parents[1] / 'frontend/static/playerx/intro.mp4'
video = clip.read_bytes()
assert hashlib.sha256(video).hexdigest() == '7c9a9fc5e5fcc57b11661288c4535b8d735c1941ae4f4a88b849a730ffd0e4e8'

# Both platforms must consume the shared upload, never a second bundled source.
for folder in ['ios/Sources', 'ios/PlayerX', 'ios/PlayerX.xcassets', 'android/src']:
    assert not any((root / folder).rglob('*.mp4'))
project = (root / 'ios/project.yml').read_text().split('\nschemes:')[0]
club, school = project.split('\n  PlayerX:')
assert 'intro.mp4' not in club and '- path: PlayerX\n' not in club
assert '- path: PlayerX\n' in school
assert '- path: ../../../frontend/static/playerx/intro.mp4\n        buildPhase: resources' in school
android = root / 'android'
gradle = (android / 'build.gradle').read_text()
assert gradle.count("frontend/static/playerx/intro.mp4") == 1
assert "from('../../../frontend/static/playerx/intro.mp4')" in gradle
name = '{http://schemas.android.com/apk/res/android}name'
for target in ['main', 'clubOS', 'playerx']:
    app = ET.parse(android / 'src' / target / 'AndroidManifest.xml').find('application')
    assert (app.get(name) == 'cy.lefteria.member.PlayerXApplication') == (target == 'playerx')
print('Approved PlayerX intro and target declarations passed')

dialog = (android / 'src/playerx/java/cy/lefteria/member/IntroDialog.java').read_text()
overlay = (root / 'ios/PlayerX/PlayerXIntro.swift').read_text()
for source in (dialog, overlay):
    assert 'Παράλειψη' in source
    for override in ('toggleSound', 'isMuted', 'player.volume', '.setVolume(', '.setStreamVolume(',
                     '.adjustStreamVolume(', '.setStreamMute(', 'speaker.', 'ImageButton'):
        assert override not in source, f'Unexpected intro audio control: {override}'
assert 'AudioAttributes.USAGE_MEDIA' in dialog
assert 'setVolumeControlStream(AudioManager.STREAM_MUSIC)' in dialog
assert dialog.index('requestAudioFocus(focus)') < dialog.index('video.start()')
# VideoView reads the media dimensions after invoking its prepared listener.
# Both denied focus and an exception must queue dismissal until those reads finish.
prepared = dialog.split('video.setOnPreparedListener(', 1)[1].split('video.setVideoURI(', 1)[0]
assert 'finish.run()' not in prepared
assert prepared.index('video.start()') < prepared.index('catch (RuntimeException') < prepared.index('timer.post(finish)')
assert 'abandonAudioFocusRequest(focus)' in dialog and 'unregisterReceiver(unplugged)' in dialog
assert 'setCategory(.playback' in overlay and '.mixWithOthers' in overlay
assert overlay.index('session.setActive(true)') < overlay.index('player.play()')
assert 'session.setActive(false' in overlay and 'player.replaceCurrentItem(with: nil)' in overlay
print('PlayerX device media volume and skip controls passed')

if len(sys.argv) > 1:
    packages = Path(sys.argv[1])
    for variant in ['clubOS', 'playerx']:
        apk, = (packages / variant / 'debug').glob('*.apk')
        with zipfile.ZipFile(apk) as archive:
            videos = [f for f in archive.namelist() if f.endswith('.mp4')]
            if variant == 'playerx':
                assert videos == ['res/raw/playerx_intro.mp4']
                assert archive.getinfo(videos[0]).compress_type == zipfile.ZIP_STORED
                assert archive.read(videos[0]) == video
            else:
                assert not videos
            classes = b''.join(archive.read(k) for k in archive.namelist() if k.endswith('.dex'))
            for descriptor in [b'PlayerXApplication;', b'IntroDialog;']:
                assert (descriptor in classes) == (variant == 'playerx')
            print(f'{variant} debug intro resource and class inventory passed')
