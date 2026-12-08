/*
  # 72 Saatlik Countdown Timer Sistemi

  1. Yeni Özellikler
    - `expires_at` sütunu - 72 saat sonraki silme zamanı
    - Otomatik silme fonksiyonu
    - Süresi dolmuş generation'ları temizleme
  
  2. Güvenlik
    - RLS politikaları korunuyor
    - Otomatik temizlik fonksiyonu
*/

-- expires_at sütunu ekle (72 saat sonrası için)
ALTER TABLE generations
ADD COLUMN IF NOT EXISTS expires_at timestamptz DEFAULT (now() + interval '72 hours');

-- Mevcut kayıtlar için expires_at değerini güncelle
UPDATE generations 
SET expires_at = created_at + interval '72 hours'
WHERE expires_at IS NULL;

-- Süresi dolmuş generation'ları otomatik silen fonksiyon
CREATE OR REPLACE FUNCTION cleanup_expired_generations()
RETURNS void
LANGUAGE plpgsql
SECURITY DEFINER
AS $$
BEGIN
  -- Süresi dolmuş generation'ları kalıcı olarak sil
  DELETE FROM generations
  WHERE expires_at < NOW()
  AND deleted_at IS NULL;
  
  -- Çöp kutusunda 7 günden fazla olan kayıtları da sil
  DELETE FROM generations
  WHERE deleted_at IS NOT NULL
  AND deleted_at < NOW() - interval '7 days';
END;
$$;

-- Kalan süreyi hesaplayan fonksiyon
CREATE OR REPLACE FUNCTION get_time_remaining(generation_id uuid)
RETURNS jsonb
LANGUAGE plpgsql
SECURITY DEFINER
AS $$
DECLARE
  v_expires_at timestamptz;
  v_remaining interval;
  v_total_seconds integer;
  v_hours integer;
  v_minutes integer;
  v_seconds integer;
BEGIN
  SELECT expires_at INTO v_expires_at
  FROM generations
  WHERE id = generation_id;
  
  IF NOT FOUND THEN
    RETURN jsonb_build_object('error', 'Generation not found');
  END IF;
  
  v_remaining := v_expires_at - NOW();
  
  IF v_remaining <= interval '0' THEN
    RETURN jsonb_build_object(
      'expired', true,
      'hours', 0,
      'minutes', 0,
      'seconds', 0,
      'total_seconds', 0
    );
  END IF;
  
  v_total_seconds := EXTRACT(EPOCH FROM v_remaining)::integer;
  v_hours := v_total_seconds / 3600;
  v_minutes := (v_total_seconds % 3600) / 60;
  v_seconds := v_total_seconds % 60;
  
  RETURN jsonb_build_object(
    'expired', false,
    'hours', v_hours,
    'minutes', v_minutes,
    'seconds', v_seconds,
    'total_seconds', v_total_seconds
  );
END;
$$;

-- Trigger: Yeni generation oluşturulduğunda expires_at otomatik set et
CREATE OR REPLACE FUNCTION set_generation_expiry()
RETURNS TRIGGER AS $$
BEGIN
  NEW.expires_at := NEW.created_at + interval '72 hours';
  RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS set_expiry_on_generation ON generations;
CREATE TRIGGER set_expiry_on_generation
  BEFORE INSERT ON generations
  FOR EACH ROW
  EXECUTE FUNCTION set_generation_expiry();

-- Index ekle performans için
CREATE INDEX IF NOT EXISTS idx_generations_expires_at ON generations(expires_at);

-- Fonksiyonlara izin ver
GRANT EXECUTE ON FUNCTION get_time_remaining TO authenticated;
GRANT EXECUTE ON FUNCTION cleanup_expired_generations TO authenticated;