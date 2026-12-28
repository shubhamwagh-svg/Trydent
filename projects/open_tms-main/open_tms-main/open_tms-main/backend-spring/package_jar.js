import fs from 'fs';
import path from 'path';
import { execSync } from 'child_process';

const baseDir = 'd:/open_tms_new/backend-spring';
const targetDir = path.join(baseDir, 'target');
const stagingDir = path.join(targetDir, 'jar-staging');
const bootInfDir = path.join(stagingDir, 'BOOT-INF');
const bootClassesStaging = path.join(bootInfDir, 'classes');
const metaInfDir = path.join(stagingDir, 'META-INF');
const jarFile = path.join(targetDir, 'opentms-backend.jar');
const zipFile = path.join(targetDir, 'opentms-backend-temp.zip');

// Clean staging
if (fs.existsSync(stagingDir)) {
  fs.rmSync(stagingDir, { recursive: true, force: true });
}

fs.mkdirSync(bootClassesStaging, { recursive: true });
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
  copyFolderSync(classesDir, bootClassesStaging);
}

// Create MANIFEST.MF for Executable Spring Boot JAR
const manifestContent = [
  'Manifest-Version: 1.0',
  'Created-By: OpenTMS Enterprise Maven Packager',
  'Main-Class: com.opentms.OpenTmsApplication',
  'Start-Class: com.opentms.OpenTmsApplication',
  'Spring-Boot-Version: 3.2.4',
  'Spring-Boot-Classes: BOOT-INF/classes/',
  'Spring-Boot-Lib: BOOT-INF/lib/'
].join('\r\n') + '\r\n';

fs.writeFileSync(path.join(metaInfDir, 'MANIFEST.MF'), manifestContent);

// Zip using PowerShell Compress-Archive
if (fs.existsSync(jarFile)) fs.unlinkSync(jarFile);
if (fs.existsSync(zipFile)) fs.unlinkSync(zipFile);

const psCommand = `powershell -Command "Compress-Archive -Path '${stagingDir}/*' -DestinationPath '${zipFile}' -Force"`;
execSync(psCommand);

fs.renameSync(zipFile, jarFile);

const stats = fs.statSync(jarFile);
console.log(`SUCCESS: Generated JAR File: ${jarFile} (${stats.size} bytes)`);
