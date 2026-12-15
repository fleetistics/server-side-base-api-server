-- The English wording of the "mfa-code" email (the data it can use is MfaCodeData in api-server/Controllers/migration/Mfa/Services).
-- Fluid (Liquid) text. The code is wrapped in <secure>...</secure> everywhere it appears, so the email sender keeps it out of what it stores.
-- The code is deliberately not in the subject: subjects show up in lock-screen and inbox previews.
-- Safe to re-run: nothing happens when the key already has an English version. The wording can be changed on Portal Admin > Message templates.
INSERT INTO notification_template ("TemplateKey", "Language", "Version", "IsActive", "Subject", "Text", "Html", "CreatedAt", "CreatedBy")
SELECT 'mfa-code', 'en', 1, TRUE,
       'Your verification code',
       'Hi {{ UserName }},

Your verification code is:
<secure>{{ Code }}</secure>

It is valid for {{ ValidMinutes }} minutes and works once. Do not share it with anyone: we will never ask you for it.

If you did not try to sign in or change your security settings, ignore this email and change your password.',
       '<p>Hi {{ UserName }},</p>
<p>Your verification code is:</p>
<p style="font-size:28px;font-weight:bold;letter-spacing:4px;font-family:monospace"><secure>{{ Code }}</secure></p>
<p>It is valid for {{ ValidMinutes }} minutes and works once. Do not share it with anyone: we will never ask you for it.</p>
<p>If you did not try to sign in or change your security settings, ignore this email and change your password.</p>',
       now(), 'seed'
WHERE NOT EXISTS (
    SELECT 1 FROM notification_template t WHERE t."TemplateKey" = 'mfa-code' AND t."Language" = 'en'
);
