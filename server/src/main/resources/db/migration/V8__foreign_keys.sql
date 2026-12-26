-- Vessels uploaded by clients that did not send a body spec
DELETE FROM vessel WHERE NOT EXISTS (SELECT 1 FROM body WHERE body.id = vessel.body_id);

ALTER TABLE vessel_votes RENAME COLUMN body TO body_id;

DELETE FROM vessel_votes
WHERE NOT EXISTS (
  SELECT 1 FROM vessel
  WHERE vessel.body_id = vessel_votes.body_id AND vessel.vessel_hash = vessel_votes.vessel_hash
);

ALTER TABLE vessel ADD FOREIGN KEY (body_id) REFERENCES body (id);

ALTER TABLE vessel_votes ADD FOREIGN KEY (body_id, vessel_hash) REFERENCES vessel (body_id, vessel_hash) ON DELETE CASCADE;
