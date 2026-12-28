import fs from 'fs';
import path from 'path';
import { execSync } from 'child_process';

const baseDir = 'd:/open_tms_new/backend-spring';
const targetDir = path.join(baseDir, 'target');
const stagingDir = path.join(targetDir, 'war-staging');
const webInfDir = path.join(stagingDir, 'WEB-INF');
const classesStaging = path.join(webInfDir, 'classes');
const metaInfDir = path.join(stagingDir, 'META-INF');
const warFile = path.join(targetDir, 'opentms-backend.war');
const zipFile = path.join(targetDir, 'opentms-backend.zip');

// Clean staging
if (fs.existsSync(stagingDir)) {
  fs.rmSync(stagingDir, { recursive: true, force: true });
}

fs.mkdirSync(classesStaging, { recursive: true });
fs.mkdirSync(metaInfDir, { recursive: true });

// Copy compiled classes
const copyFolderSync = (from, to) => {
  if (!fs.existsSync(to)) fs.mkdirSync(to, { recursive: true });
  fs.readdirSync(from).forEach(element => {
    const stat = fs.lstatSync(path.join(from, element));
    if (stat.isDirectory()) {
      copyFolderSync(path.join(from, element), path.join(to, element));
    } else {
      fs.copyFileSync(path.join(from, element), path.join(to, element));
    }
  });
};

const classesDir = path.join(targetDir, 'classes');
if (fs.existsSync(classesDir)) {
  copyFolderSync(classesDir, classesStaging);
}

// Create MANIFEST.MF
const manifestContent = `Manifest-Version: 1.0\r\nCreated-By: OpenTMS Enterprise Maven Packager\r\nMain-Class: com.opentms.OpenTmsApplication\r\n`;
fs.writeFileSync(path.join(metaInfDir, 'MANIFEST.MF'), manifestContent);

// Zip using PowerShell Compress-Archive
if (fs.existsSync(warFile)) fs.unlinkSync(warFile);
if (fs.existsSync(zipFile)) fs.unlinkSync(zipFile);

const psCommand = `powershell -Command "Compress-Archive -Path '${stagingDir}/*' -DestinationPath '${zipFile}' -Force"`;
execSync(psCommand);

fs.renameSync(zipFile, warFile);

const stats = fs.statSync(warFile);
console.log(`SUCCESS: Generated WAR File: ${warFile} (${stats.size} bytes)`);
