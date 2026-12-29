"""Sign, install and launch Raptra on a paired iPhone. Use the user's Xcode account only."""
import json
import os
import re
import subprocess as sp
from pathlib import Path
from tempfile import TemporaryDirectory

ROOT = Path(__file__).resolve().parent
PROJECT = 'Raptra.xcodeproj'

def output(*args):
    return sp.check_output(args, text=True, cwd=ROOT)

def phones():
    devices = json.loads(output('xcrun', 'xcdevice', 'list', '--timeout', '8'))
    return [d for d in devices if not d.get('simulator', True) and d.get('available') and
            d.get('platform') == 'com.apple.platform.iphoneos' and
            d.get('modelCode', '').startswith('iPhone') and d.get('identifier')]

def signing_teams():
    # Only look at public certificates with a matching usable signing identity.
    names = output('security', 'find-identity', '-v', '-p', 'codesigning')
    if 'Apple Development:' not in names:
        return []
    pem = output('security', 'find-certificate', '-a', '-c', 'Apple Development:', '-p')
    teams = set()
    for cert in re.findall(r'-----BEGIN CERTIFICATE-----.*?-----END CERTIFICATE-----', pem, re.S):
        info = sp.check_output(['openssl', 'x509', '-noout', '-fingerprint', '-sha1', '-subject', '-nameopt', 'RFC2253'],
                               input=cert+'\n', text=True)
        fingerprint = re.search(r'(?i)fingerprint=([0-9a-f:]+)', info)
        team = re.search(r'\bOU=([A-Z0-9]{10})\b', info)
        if team and fingerprint and fingerprint.group(1).replace(':', '').upper() in names.upper():
            teams.add(team.group(1))
    return sorted(teams)

def select(label, items, display):
    if len(items) == 1:
        return items[0]
    for index, item in enumerate(items):
        print(index+1, display(item))
    value = input('Choose '+label+' number or press Return to cancel: ').strip()
    if not value.isdigit() or not 1 <= int(value) <= len(items):
        raise SystemExit('No selection. Nothing installed.')
    return items[int(value)-1]

def setup():
    print('Open Xcode > Settings > Apple Accounts and sign in. Select Raptra > Signing & Capabilities.')
    print('Choose your Personal Team. Connect and unlock the iPhone, select it at the top and press Command-R.')
    sp.run(['open', PROJECT], cwd=ROOT)

def main():
    os.chdir(ROOT)
    try:
        devices = phones()
        teams = signing_teams()
        if not devices or not teams:
            print('No available iPhone or Apple Development signing identity was found.')
            return setup()
        phone = select('iPhone', devices, lambda item: item.get('name', 'iPhone'))
        team = select('Apple signing team', teams, str)
        device = phone['identifier']
        bundle = 'in.mahasuf.raptra.native'
        print('Device:', phone.get('name', 'iPhone'), '    Team:', team)
        if input('Allow Xcode to provision Raptra and install it on this phone? [y/N] ').lower().strip() not in ('yes','y'):
            return
        with TemporaryDirectory(prefix='Raptra-build-') as build:
            sp.run(['xcodebuild','-quiet','-project',PROJECT,'-scheme','Raptra','-configuration','Debug',
                    '-destination','platform=iOS,id='+device,'-derivedDataPath',build,
                    '-allowProvisioningUpdates','-allowProvisioningDeviceRegistration',
                    'DEVELOPMENT_TEAM='+team, 'CODE_SIGN_STYLE=Automatic','build'],check=True)
            app = Path(build)/'Build/Products/Debug-iphoneos/Raptra.app'
            sp.run(['codesign','--verify','--strict',str(app)],check=True)
            sp.run(['xcrun','devicectl','device','install','app','--device',device,str(app)],check=True)
            sp.run(['xcrun','devicectl','device','process','launch','--device',device,bundle],check=True)
        print('Raptra opened. Choose Scan code inside Raptra to link your Mac.')
    except (sp.CalledProcessError, OSError, ValueError) as e:
        print('Could not finish automatic installation.', e)
        setup()
        raise SystemExit(1)

if __name__ == '__main__':
    main()
