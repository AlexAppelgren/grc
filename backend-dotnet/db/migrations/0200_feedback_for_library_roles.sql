-- Feedback is for everyone who can sign in (FBK-01, docs/seb/SPEC.md section 5). A person who
-- holds only a library team role signs in too, so library_editor and platform_admin carry
-- feedback.create, as the organisation's system roles have since 0003.
UPDATE platform_role SET permissions = array_append(permissions, 'feedback.create')
WHERE is_system AND NOT ('feedback.create' = ANY (permissions));
