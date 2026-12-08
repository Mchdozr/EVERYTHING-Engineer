import React, { createContext, useContext, useState, useEffect, ReactNode } from 'react';

export type Language = 'tr' | 'en' | 'de';

interface LanguageContextType {
  language: Language;
  setLanguage: (lang: Language) => void;
  t: (key: string) => string;
  formatDate: (date: string) => string;
  formatTime: (date: string) => string;
}

const translations = {
  tr: {
    // Header
    'header.credits': 'Kredi',
    'header.buyCredits': 'Kredi Satın Al',
    'header.signIn': 'Giriş Yap',
    'header.profileSettings': 'Profil Ayarları',
    'header.signOut': 'Çıkış Yap',

    // Sidebar
    'sidebar.studio': 'Stüdyo',
    'sidebar.gallery': 'Galeri',
    'sidebar.trash': 'Çöp Kutusu',
    'sidebar.about': 'Hakkında',
    'sidebar.subscription': 'Abonelik',

    // Studio
    'studio.selectModel': 'Model Seç',
    'studio.selectGarment': 'Kıyafet Seç',
    'studio.result': 'Sonuç',
    'studio.category': 'Kategori',
    'studio.top': 'Üst',
    'studio.bottom': 'Alt',
    'studio.fullBody': 'Tam Vücut',
    'studio.generate': 'Oluştur',
    'studio.generating': 'Oluşturuluyor...',
    'studio.starting': 'Başlatılıyor...',
    'studio.processing': 'İşleniyor...',
    'studio.dropImage': 'Resmi buraya bırakın veya yüklemek için tıklayın',
    'studio.dropImageHere': 'Resmi buraya bırakın',
    'studio.maxSize': 'Maksimum boyut: 5MB',
    'studio.supportedFormats': 'Desteklenen formatlar: JPG, PNG, WebP',
    'studio.processingModel': 'Model işleniyor...',
    'studio.waitingToStart': 'Başlamak için bekleniyor...',
    'studio.processingRequest': 'İsteğiniz işleniyor...',
    'studio.generationCompleted': 'Oluşturma tamamlandı!',
    'studio.generationFailed': 'Oluşturma başarısız. Lütfen tekrar deneyin.',
    'studio.uploadImages': 'Başlamak için resimleri yükleyin',

    // Generation Settings
    'settings.performance': 'Performans',
    'settings.balanced': 'Dengeli',
    'settings.quality': 'Kalite',
    'settings.numSamples': 'Örnek Sayısı',
    'settings.seed': 'Tohum',

    // Gallery
    'gallery.title': 'Galerim',
    'gallery.all': 'Tümü',
    'gallery.favorites': 'Favoriler',
    'gallery.noGenerations': 'Henüz oluşturma yok.',
    'gallery.noFavorites': 'Henüz favori oluşturma yok.',
    'gallery.download': 'İndir',
    'gallery.addToFavorites': 'Favorilere ekle',
    'gallery.removeFromFavorites': 'Favorilerden çıkar',
    'gallery.moveToTrash': 'Çöp kutusuna taşı',

    // Deleted View
    'deleted.title': 'Silinen Öğeler',
    'deleted.noItems': 'Silinen öğe yok',
    'deleted.restore': 'Geri Yükle',
    'deleted.deletePermanently': 'Kalıcı olarak sil',

    // About
    'about.title': 'TryOnAI Studio Hakkında',
    'about.subtitle': 'Yapay zeka ile moda deneyimini devrimleştiriyoruz',
    'about.aiPowered': 'AI Destekli Moda',
    'about.aiDescription': 'Çarpıcı sanal deneme oluşturan son teknoloji AI teknolojimizle modanın geleceğini deneyimleyin.',
    'about.lightningFast': 'Yıldırım Hızında',
    'about.fastDescription': 'Optimize edilmiş işleme hattımız ve yüksek performanslı altyapımızla saniyeler içinde sonuç alın.',
    'about.securePrivate': 'Güvenli ve Özel',
    'about.securityDescription': 'Verileriniz kurumsal düzeyde güvenlikle korunur. İzniniz olmadan resimlerinizi asla paylaşmayız.',
    'about.builtForEveryone': 'Herkes İçin Yapıldı',
    'about.everyoneDescription': 'Moda meraklısı veya işletme sahibi olun, platformumuz ihtiyaçlarınızı karşılamak için tasarlandı.',
    'about.ourMission': 'Misyonumuz',
    'about.missionText1': 'TryOnAI Studio\'da, dijital ve fiziksel moda arasındaki boşluğu kapatarak çevrimiçi alışveriş deneyimini dönüştürme misyonundayız. AI destekli platformumuz, kullanıcıların evlerinin rahatlığında güvenli satın alma kararları vermelerine yardımcı olarak, benzersiz gerçekçilikle kıyafetleri sanal olarak denemelerini sağlar.',
    'about.missionText2': 'Teknolojinin modayla etkileşim kurma şeklimizi geliştirmesi gerektiğine, onu herkes için daha erişilebilir, sürdürülebilir ve keyifli hale getirmesi gerektiğine inanıyoruz. Fiziksel deneme ve iade ihtiyacını azaltarak, sadece alışveriş deneyimini iyileştirmiyoruz - daha sürdürülebilir bir moda endüstrisine katkıda bulunuyoruz.',

    // Auth
    'auth.createAccount': 'Hesap Oluştur',
    'auth.signIn': 'Giriş Yap',
    'auth.firstName': 'Ad',
    'auth.lastName': 'Soyad',
    'auth.email': 'E-posta Adresi',
    'auth.password': 'Şifre',
    'auth.confirmPassword': 'Şifreyi Onayla',
    'auth.alreadyHaveAccount': 'Zaten hesabınız var mı?',
    'auth.dontHaveAccount': 'Hesabınız yok mu?',
    'auth.creatingAccount': 'Hesap Oluşturuluyor...',
    'auth.signingIn': 'Giriş Yapılıyor...',
    'auth.passwordsNotMatch': 'Şifreler eşleşmiyor',
    'auth.passwordTooShort': 'Şifre en az 6 karakter olmalıdır',
    'auth.verifyEmail': 'E-postanızı Doğrulayın',
    'auth.emailVerified': 'E-posta Doğrulandı!',
    'auth.verificationFailed': 'Doğrulama Başarısız',
    'auth.verificationSent': 'Doğrulama e-postası gönderildi:',
    'auth.checkInbox': 'Lütfen gelen kutunuzu kontrol edin ve doğrulama bağlantısına tıklayın.',
    'auth.emailVerifiedSuccess': 'E-postanız başarıyla doğrulandı. Giriş sayfasına yönlendiriliyorsunuz...',
    'auth.backToSignIn': 'Giriş Sayfasına Dön',

    // Profile
    'profile.settings': 'Profil Ayarları',
    'profile.saving': 'Kaydediliyor...',
    'profile.saveChanges': 'Değişiklikleri Kaydet',
    'profile.updateSuccess': 'Profil başarıyla güncellendi!',

    // Subscription
    'subscription.choosePlan': 'Plan Seçin',
    'subscription.yearly': 'Yıllık',
    'subscription.monthly': 'Aylık',
    'subscription.basicPlan': 'Temel Plan',
    'subscription.proPlan': 'Pro Plan',
    'subscription.agencyPlan': 'Ajans Planı',
    'subscription.startNow': 'Şimdi Başla',
    'subscription.month': 'ay',

    // Common
    'common.loading': 'Yükleniyor...',
    'common.error': 'Hata',
    'common.success': 'Başarılı',
    'common.cancel': 'İptal',
    'common.save': 'Kaydet',
    'common.delete': 'Sil',
    'common.edit': 'Düzenle',
    'common.close': 'Kapat',

    // Date formats
    'date.today': 'Bugün',
    'date.yesterday': 'Dün',
    'date.daysAgo': 'gün önce',
    'date.weeksAgo': 'hafta önce',
    'date.monthsAgo': 'ay önce',
  },
  en: {
    // Header
    'header.credits': 'Credits',
    'header.buyCredits': 'Buy Credits',
    'header.signIn': 'Sign In',
    'header.profileSettings': 'Profile Settings',
    'header.signOut': 'Sign Out',

    // Sidebar
    'sidebar.studio': 'Studio',
    'sidebar.gallery': 'Gallery',
    'sidebar.trash': 'Trash',
    'sidebar.about': 'About',
    'sidebar.subscription': 'Subscription',

    // Studio
    'studio.selectModel': 'Select Model',
    'studio.selectGarment': 'Select Garment',
    'studio.result': 'Result',
    'studio.category': 'Category',
    'studio.top': 'Top',
    'studio.bottom': 'Bottom',
    'studio.fullBody': 'Full-body',
    'studio.generate': 'Generate',
    'studio.generating': 'Generating...',
    'studio.starting': 'Starting...',
    'studio.processing': 'Processing...',
    'studio.dropImage': 'Drop image here or click to upload',
    'studio.dropImageHere': 'Drop image here',
    'studio.maxSize': 'Maximum size: 5MB',
    'studio.supportedFormats': 'Supported formats: JPG, PNG, WebP',
    'studio.processingModel': 'Processing model...',
    'studio.waitingToStart': 'Waiting to start...',
    'studio.processingRequest': 'Processing your request...',
    'studio.generationCompleted': 'Generation completed!',
    'studio.generationFailed': 'Generation failed. Please try again.',
    'studio.uploadImages': 'Upload images to start',

    // Generation Settings
    'settings.performance': 'Performance',
    'settings.balanced': 'Balanced',
    'settings.quality': 'Quality',
    'settings.numSamples': 'Number of Samples',
    'settings.seed': 'Seed',

    // Gallery
    'gallery.title': 'My Gallery',
    'gallery.all': 'All',
    'gallery.favorites': 'Favorites',
    'gallery.noGenerations': 'No generations yet.',
    'gallery.noFavorites': 'No favorite generations yet.',
    'gallery.download': 'Download',
    'gallery.addToFavorites': 'Add to favorites',
    'gallery.removeFromFavorites': 'Remove from favorites',
    'gallery.moveToTrash': 'Move to trash',

    // Deleted View
    'deleted.title': 'Deleted Items',
    'deleted.noItems': 'No deleted items',
    'deleted.restore': 'Restore',
    'deleted.deletePermanently': 'Delete permanently',

    // About
    'about.title': 'About TryOnAI Studio',
    'about.subtitle': 'Revolutionizing the way people experience fashion through artificial intelligence',
    'about.aiPowered': 'AI-Powered Fashion',
    'about.aiDescription': 'Experience the future of fashion with our state-of-the-art AI technology that creates stunning virtual try-ons.',
    'about.lightningFast': 'Lightning Fast',
    'about.fastDescription': 'Get results in seconds with our optimized processing pipeline and high-performance infrastructure.',
    'about.securePrivate': 'Secure & Private',
    'about.securityDescription': 'Your data is protected with enterprise-grade security. We never share your images without permission.',
    'about.builtForEveryone': 'Built for Everyone',
    'about.everyoneDescription': 'Whether you\'re a fashion enthusiast or a business owner, our platform is designed to meet your needs.',
    'about.ourMission': 'Our Mission',
    'about.missionText1': 'At TryOnAI Studio, we\'re on a mission to transform the online shopping experience by bridging the gap between digital and physical fashion. Our AI-powered platform enables users to virtually try on clothes with unprecedented realism, helping them make confident purchase decisions from the comfort of their homes.',
    'about.missionText2': 'We believe that technology should enhance the way we interact with fashion, making it more accessible, sustainable, and enjoyable for everyone. By reducing the need for physical try-ons and returns, we\'re not just improving the shopping experience – we\'re contributing to a more sustainable fashion industry.',

    // Auth
    'auth.createAccount': 'Create Account',
    'auth.signIn': 'Sign In',
    'auth.firstName': 'First Name',
    'auth.lastName': 'Last Name',
    'auth.email': 'Email Address',
    'auth.password': 'Password',
    'auth.confirmPassword': 'Confirm Password',
    'auth.alreadyHaveAccount': 'Already have an account?',
    'auth.dontHaveAccount': 'Don\'t have an account?',
    'auth.creatingAccount': 'Creating Account...',
    'auth.signingIn': 'Signing In...',
    'auth.passwordsNotMatch': 'Passwords do not match',
    'auth.passwordTooShort': 'Password must be at least 6 characters long',
    'auth.verifyEmail': 'Verify Your Email',
    'auth.emailVerified': 'Email Verified!',
    'auth.verificationFailed': 'Verification Failed',
    'auth.verificationSent': 'We\'ve sent a verification email to:',
    'auth.checkInbox': 'Please check your inbox and click the verification link.',
    'auth.emailVerifiedSuccess': 'Your email has been verified successfully. Redirecting to login...',
    'auth.backToSignIn': 'Back to Sign In',

    // Profile
    'profile.settings': 'Profile Settings',
    'profile.saving': 'Saving...',
    'profile.saveChanges': 'Save Changes',
    'profile.updateSuccess': 'Profile updated successfully!',

    // Subscription
    'subscription.choosePlan': 'Choose a Plan',
    'subscription.yearly': 'Yearly',
    'subscription.monthly': 'Monthly',
    'subscription.basicPlan': 'Basic Plan',
    'subscription.proPlan': 'Pro Plan',
    'subscription.agencyPlan': 'Agency Plan',
    'subscription.startNow': 'Start Now',
    'subscription.month': 'month',

    // Common
    'common.loading': 'Loading...',
    'common.error': 'Error',
    'common.success': 'Success',
    'common.cancel': 'Cancel',
    'common.save': 'Save',
    'common.delete': 'Delete',
    'common.edit': 'Edit',
    'common.close': 'Close',

    // Date formats
    'date.today': 'Today',
    'date.yesterday': 'Yesterday',
    'date.daysAgo': 'days ago',
    'date.weeksAgo': 'weeks ago',
    'date.monthsAgo': 'months ago',
  },
  de: {
    // Header
    'header.credits': 'Credits',
    'header.buyCredits': 'Credits Kaufen',
    'header.signIn': 'Anmelden',
    'header.profileSettings': 'Profil-Einstellungen',
    'header.signOut': 'Abmelden',

    // Sidebar
    'sidebar.studio': 'Studio',
    'sidebar.gallery': 'Galerie',
    'sidebar.trash': 'Papierkorb',
    'sidebar.about': 'Über',
    'sidebar.subscription': 'Abonnement',

    // Studio
    'studio.selectModel': 'Modell Auswählen',
    'studio.selectGarment': 'Kleidungsstück Auswählen',
    'studio.result': 'Ergebnis',
    'studio.category': 'Kategorie',
    'studio.top': 'Oberteil',
    'studio.bottom': 'Unterteil',
    'studio.fullBody': 'Ganzkörper',
    'studio.generate': 'Generieren',
    'studio.generating': 'Generiere...',
    'studio.starting': 'Starte...',
    'studio.processing': 'Verarbeite...',
    'studio.dropImage': 'Bild hier ablegen oder zum Hochladen klicken',
    'studio.dropImageHere': 'Bild hier ablegen',
    'studio.maxSize': 'Maximale Größe: 5MB',
    'studio.supportedFormats': 'Unterstützte Formate: JPG, PNG, WebP',
    'studio.processingModel': 'Modell wird verarbeitet...',
    'studio.waitingToStart': 'Warten auf Start...',
    'studio.processingRequest': 'Ihre Anfrage wird verarbeitet...',
    'studio.generationCompleted': 'Generierung abgeschlossen!',
    'studio.generationFailed': 'Generierung fehlgeschlagen. Bitte versuchen Sie es erneut.',
    'studio.uploadImages': 'Bilder hochladen um zu starten',

    // Generation Settings
    'settings.performance': 'Leistung',
    'settings.balanced': 'Ausgewogen',
    'settings.quality': 'Qualität',
    'settings.numSamples': 'Anzahl der Proben',
    'settings.seed': 'Seed',

    // Gallery
    'gallery.title': 'Meine Galerie',
    'gallery.all': 'Alle',
    'gallery.favorites': 'Favoriten',
    'gallery.noGenerations': 'Noch keine Generierungen.',
    'gallery.noFavorites': 'Noch keine Favoriten-Generierungen.',
    'gallery.download': 'Herunterladen',
    'gallery.addToFavorites': 'Zu Favoriten hinzufügen',
    'gallery.removeFromFavorites': 'Aus Favoriten entfernen',
    'gallery.moveToTrash': 'In Papierkorb verschieben',

    // Deleted View
    'deleted.title': 'Gelöschte Elemente',
    'deleted.noItems': 'Keine gelöschten Elemente',
    'deleted.restore': 'Wiederherstellen',
    'deleted.deletePermanently': 'Dauerhaft löschen',

    // About
    'about.title': 'Über TryOnAI Studio',
    'about.subtitle': 'Revolutionierung der Art, wie Menschen Mode durch künstliche Intelligenz erleben',
    'about.aiPowered': 'KI-gestützte Mode',
    'about.aiDescription': 'Erleben Sie die Zukunft der Mode mit unserer hochmodernen KI-Technologie, die atemberaubende virtuelle Anproben erstellt.',
    'about.lightningFast': 'Blitzschnell',
    'about.fastDescription': 'Erhalten Sie Ergebnisse in Sekunden mit unserer optimierten Verarbeitungspipeline und Hochleistungsinfrastruktur.',
    'about.securePrivate': 'Sicher & Privat',
    'about.securityDescription': 'Ihre Daten sind mit Unternehmenssicherheit geschützt. Wir teilen Ihre Bilder niemals ohne Erlaubnis.',
    'about.builtForEveryone': 'Für Jeden Gemacht',
    'about.everyoneDescription': 'Ob Sie ein Mode-Enthusiast oder Geschäftsinhaber sind, unsere Plattform ist darauf ausgelegt, Ihre Bedürfnisse zu erfüllen.',
    'about.ourMission': 'Unsere Mission',
    'about.missionText1': 'Bei TryOnAI Studio haben wir uns zur Aufgabe gemacht, das Online-Shopping-Erlebnis zu transformieren, indem wir die Lücke zwischen digitaler und physischer Mode schließen. Unsere KI-gestützte Plattform ermöglicht es Benutzern, Kleidung mit beispielloser Realität virtuell anzuprobieren und hilft ihnen, selbstbewusste Kaufentscheidungen bequem von zu Hause aus zu treffen.',
    'about.missionText2': 'Wir glauben, dass Technologie die Art verbessern sollte, wie wir mit Mode interagieren, und sie für alle zugänglicher, nachhaltiger und angenehmer machen sollte. Durch die Reduzierung des Bedarfs an physischen Anproben und Rücksendungen verbessern wir nicht nur das Einkaufserlebnis – wir tragen zu einer nachhaltigeren Modeindustrie bei.',

    // Auth
    'auth.createAccount': 'Konto Erstellen',
    'auth.signIn': 'Anmelden',
    'auth.firstName': 'Vorname',
    'auth.lastName': 'Nachname',
    'auth.email': 'E-Mail-Adresse',
    'auth.password': 'Passwort',
    'auth.confirmPassword': 'Passwort Bestätigen',
    'auth.alreadyHaveAccount': 'Haben Sie bereits ein Konto?',
    'auth.dontHaveAccount': 'Haben Sie kein Konto?',
    'auth.creatingAccount': 'Konto wird erstellt...',
    'auth.signingIn': 'Anmeldung läuft...',
    'auth.passwordsNotMatch': 'Passwörter stimmen nicht überein',
    'auth.passwordTooShort': 'Passwort muss mindestens 6 Zeichen lang sein',
    'auth.verifyEmail': 'E-Mail Verifizieren',
    'auth.emailVerified': 'E-Mail Verifiziert!',
    'auth.verificationFailed': 'Verifizierung Fehlgeschlagen',
    'auth.verificationSent': 'Wir haben eine Verifizierungs-E-Mail gesendet an:',
    'auth.checkInbox': 'Bitte überprüfen Sie Ihren Posteingang und klicken Sie auf den Verifizierungslink.',
    'auth.emailVerifiedSuccess': 'Ihre E-Mail wurde erfolgreich verifiziert. Weiterleitung zur Anmeldung...',
    'auth.backToSignIn': 'Zurück zur Anmeldung',

    // Profile
    'profile.settings': 'Profil-Einstellungen',
    'profile.saving': 'Speichere...',
    'profile.saveChanges': 'Änderungen Speichern',
    'profile.updateSuccess': 'Profil erfolgreich aktualisiert!',

    // Subscription
    'subscription.choosePlan': 'Plan Wählen',
    'subscription.yearly': 'Jährlich',
    'subscription.monthly': 'Monatlich',
    'subscription.basicPlan': 'Basis-Plan',
    'subscription.proPlan': 'Pro-Plan',
    'subscription.agencyPlan': 'Agentur-Plan',
    'subscription.startNow': 'Jetzt Starten',
    'subscription.month': 'Monat',

    // Common
    'common.loading': 'Lädt...',
    'common.error': 'Fehler',
    'common.success': 'Erfolgreich',
    'common.cancel': 'Abbrechen',
    'common.save': 'Speichern',
    'common.delete': 'Löschen',
    'common.edit': 'Bearbeiten',
    'common.close': 'Schließen',

    // Date formats
    'date.today': 'Heute',
    'date.yesterday': 'Gestern',
    'date.daysAgo': 'Tage her',
    'date.weeksAgo': 'Wochen her',
    'date.monthsAgo': 'Monate her',
  }
};

const LanguageContext = createContext<LanguageContextType | undefined>(undefined);

export const LanguageProvider: React.FC<{ children: ReactNode }> = ({ children }) => {
  const [language, setLanguageState] = useState<Language>(() => {
    const saved = localStorage.getItem('tryonai_language');
    if (saved && ['tr', 'en', 'de'].includes(saved)) {
      return saved as Language;
    }
    // Tarayıcı dilini kontrol et
    const browserLang = navigator.language.split('-')[0];
    if (['tr', 'en', 'de'].includes(browserLang)) {
      return browserLang as Language;
    }
    return 'en';
  });

  const setLanguage = (lang: Language) => {
    localStorage.setItem('tryonai_language', lang);
    setLanguageState(lang);
  };

  const t = (key: string): string => {
    return translations[language][key] || key;
  };

  const formatDate = (date: string): string => {
    const dateObj = new Date(date);
    const now = new Date();
    const diffTime = Math.abs(now.getTime() - dateObj.getTime());
    const diffDays = Math.ceil(diffTime / (1000 * 60 * 60 * 24));

    if (diffDays === 1) {
      return t('date.today');
    } else if (diffDays === 2) {
      return t('date.yesterday');
    } else if (diffDays <= 7) {
      return `${diffDays - 1} ${t('date.daysAgo')}`;
    } else if (diffDays <= 30) {
      const weeks = Math.floor((diffDays - 1) / 7);
      return `${weeks} ${t('date.weeksAgo')}`;
    } else if (diffDays <= 365) {
      const months = Math.floor((diffDays - 1) / 30);
      return `${months} ${t('date.monthsAgo')}`;
    }

    // Uzun tarihler için yerel format
    return dateObj.toLocaleDateString(language === 'tr' ? 'tr-TR' : language === 'de' ? 'de-DE' : 'en-US', {
      year: 'numeric',
      month: 'short',
      day: 'numeric',
    });
  };

  const formatTime = (date: string): string => {
    return new Date(date).toLocaleTimeString(language === 'tr' ? 'tr-TR' : language === 'de' ? 'de-DE' : 'en-US', {
      hour: '2-digit',
      minute: '2-digit',
    });
  };

  return (
    <LanguageContext.Provider value={{
      language,
      setLanguage,
      t,
      formatDate,
      formatTime
    }}>
      {children}
    </LanguageContext.Provider>
  );
};

export const useLanguage = (): LanguageContextType => {
  const context = useContext(LanguageContext);
  if (context === undefined) {
    throw new Error('useLanguage must be used within a LanguageProvider');
  }
  return context;
};