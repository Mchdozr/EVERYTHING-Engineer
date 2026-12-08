/*
  # Gallery ve Trash Fonksiyonları

  1. Sütun Kontrolleri
    - `is_favorite` sütunu varsa eklenmez
    - `deleted_at` sütunu varsa eklenmez
  
  2. İndeksler
    - Favoriler için performans indeksi
    - Silinmiş öğeler için performans indeksi
  
  3. Fonksiyonlar
    - `toggle_favorite` - Favori durumunu değiştirir
    - `soft_delete_generation` - Öğeyi çöp kutusuna taşır
    - `restore_generation` - Öğeyi çöp kutusundan geri getirir
    - `permanent_delete_generation` - Öğeyi kalıcı olarak siler
*/

-- Sütunları sadece yoksa ekle
DO $$
BEGIN
  IF NOT EXISTS (
    SELECT 1 FROM information_schema.columns
    WHERE table_name = 'generations' AND column_name = 'is_favorite'
  ) THEN
    ALTER TABLE generations ADD COLUMN is_favorite boolean DEFAULT false;
  END IF;
  
  IF NOT EXISTS (
    SELECT 1 FROM information_schema.columns
    WHERE table_name = 'generations' AND column_name = 'deleted_at'
  ) THEN
    ALTER TABLE generations ADD COLUMN deleted_at timestamptz DEFAULT null;
  END IF;
END $$;

-- İndeksleri sadece yoksa ekle
CREATE INDEX IF NOT EXISTS idx_generations_is_favorite ON generations(is_favorite) WHERE is_favorite = true;
CREATE INDEX IF NOT EXISTS idx_generations_deleted_at ON generations(deleted_at) WHERE deleted_at IS NOT NULL;

-- Mevcut fonksiyonları sil
DROP FUNCTION IF EXISTS soft_delete_generation(uuid);
DROP FUNCTION IF EXISTS restore_generation(uuid);
DROP FUNCTION IF EXISTS permanent_delete_generation(uuid);

-- toggle_favorite fonksiyonu
CREATE OR REPLACE FUNCTION toggle_favorite(generation_id uuid)
RETURNS jsonb
LANGUAGE plpgsql
SECURITY DEFINER
AS $$
DECLARE
  new_state boolean;
BEGIN
  UPDATE generations
  SET 
    is_favorite = NOT is_favorite,
    updated_at = NOW()
  WHERE id = generation_id
  AND auth.uid() = user_id
  RETURNING is_favorite INTO new_state;
  
  IF NOT FOUND THEN
    RAISE EXCEPTION 'Generation not found or access denied';
  END IF;
  
  RETURN jsonb_build_object('is_favorite', new_state);
END;
$$;

-- soft_delete_generation fonksiyonu
CREATE FUNCTION soft_delete_generation(generation_id uuid)
RETURNS void
LANGUAGE plpgsql
SECURITY DEFINER
AS $$
BEGIN
  UPDATE generations
  SET 
    deleted_at = NOW(),
    updated_at = NOW()
  WHERE id = generation_id
  AND auth.uid() = user_id
  AND deleted_at IS NULL;
  
  IF NOT FOUND THEN
    RAISE EXCEPTION 'Generation not found or already deleted';
  END IF;
END;
$$;

-- restore_generation fonksiyonu
CREATE FUNCTION restore_generation(generation_id uuid)
RETURNS void
LANGUAGE plpgsql
SECURITY DEFINER
AS $$
BEGIN
  UPDATE generations
  SET 
    deleted_at = NULL,
    updated_at = NOW()
  WHERE id = generation_id
  AND auth.uid() = user_id
  AND deleted_at IS NOT NULL;
  
  IF NOT FOUND THEN
    RAISE EXCEPTION 'Generation not found or not deleted';
  END IF;
END;
$$;

-- permanent_delete_generation fonksiyonu
CREATE FUNCTION permanent_delete_generation(generation_id uuid)
RETURNS void
LANGUAGE plpgsql
SECURITY DEFINER
AS $$
BEGIN
  DELETE FROM generations
  WHERE id = generation_id
  AND auth.uid() = user_id
  AND deleted_at IS NOT NULL;
  
  IF NOT FOUND THEN
    RAISE EXCEPTION 'Generation not found or not in trash';
  END IF;
END;
$$;