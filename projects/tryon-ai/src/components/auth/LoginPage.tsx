import React, { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Shirt, Loader2 } from 'lucide-react';
import { supabase } from '../../lib/supabase';
import { useAppContext } from '../../contexts/AppContext';
import { useLanguage } from '../../contexts/LanguageContext';
import LanguageSelector from '../ui/LanguageSelector';

const LoginPage: React.FC = () => {
  const [isSignUp, setIsSignUp] = useState(false);
  const [firstName, setFirstName] = useState('');
  const [lastName, setLastName] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const navigate = useNavigate();
  const { user } = useAppContext();
  const { t } = useLanguage();

  if (user) {
    navigate('/');
    return null;
  }

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);

    if (isSignUp) {
      if (password !== confirmPassword) {
        setError(t('auth.passwordsNotMatch'));
        return;
      }

      if (password.length < 6) {
        setError(t('auth.passwordTooShort'));
        return;
      }
    }

    setLoading(true);

    try {
      if (isSignUp) {
        const { data, error } = await supabase.auth.signUp({
          email,
          password,
          options: {
            data: {
              first_name: firstName,
              last_name: lastName
            },
            emailRedirectTo: `${window.location.origin}/verify-email`
          }
        });
        
        if (error) throw error;
        
        sessionStorage.setItem('verificationEmail', email);
        navigate('/verify-email');
      } else {
        const { error } = await supabase.auth.signInWithPassword({
          email,
          password,
        });
        if (error) throw error;
        navigate('/');
      }
    } catch (err) {
      setError(err instanceof Error ? err.message : 'An error occurred');
    } finally {
      setLoading(false);
    }
  };

  return (
    <div className="min-h-screen bg-[#1F1F1F] flex items-center justify-center p-4">
      <div className="w-full max-w-md">
        <div className="text-center mb-8">
          <div className="inline-flex items-center justify-center bg-white p-2 rounded-lg mb-4">
            <Shirt size={24} className="text-black" />
          </div>
          <h1 className="text-2xl font-bold text-white">TRYONAI STUDIO</h1>
          <p className="text-gray-400 mt-2">AI-powered fashion experience</p>
        </div>

        <div className="bg-[#222222] rounded-xl p-6 shadow-xl border border-[#333333]">
          <div className="flex justify-between items-center mb-6">
            <h2 className="text-xl font-semibold text-center text-white">
              {isSignUp ? t('auth.createAccount') : t('auth.signIn')}
            </h2>
            <LanguageSelector />
          </div>

          <form onSubmit={handleSubmit} className="space-y-4">
            {isSignUp && (
              <>
                <div className="grid grid-cols-2 gap-4">
                  <div>
                    <label htmlFor="firstName\" className="block text-sm font-medium text-gray-300 mb-1">
                      {t('auth.firstName')}
                    </label>
                    <input
                      type="text"
                      id="firstName"
                      value={firstName}
                      onChange={(e) => setFirstName(e.target.value)}
                      className="w-full bg-[#333333] border border-[#444444] rounded-lg px-4 py-2.5 text-white focus:outline-none focus:ring-2 focus:ring-[#F8D74B] focus:border-transparent transition duration-200"
                      required
                    />
                  </div>
                  <div>
                    <label htmlFor="lastName" className="block text-sm font-medium text-gray-300 mb-1">
                      {t('auth.lastName')}
                    </label>
                    <input
                      type="text"
                      id="lastName"
                      value={lastName}
                      onChange={(e) => setLastName(e.target.value)}
                      className="w-full bg-[#333333] border border-[#444444] rounded-lg px-4 py-2.5 text-white focus:outline-none focus:ring-2 focus:ring-[#F8D74B] focus:border-transparent transition duration-200"
                      required
                    />
                  </div>
                </div>
              </>
            )}

            <div>
              <label htmlFor="email" className="block text-sm font-medium text-gray-300 mb-1">
                {t('auth.email')}
              </label>
              <input
                type="email"
                id="email"
                value={email}
                onChange={(e) => setEmail(e.target.value)}
                className="w-full bg-[#333333] border border-[#444444] rounded-lg px-4 py-2.5 text-white focus:outline-none focus:ring-2 focus:ring-[#F8D74B] focus:border-transparent transition duration-200"
                required
              />
            </div>

            <div>
              <label htmlFor="password" className="block text-sm font-medium text-gray-300 mb-1">
                {t('auth.password')}
              </label>
              <input
                type="password"
                id="password"
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                className="w-full bg-[#333333] border border-[#444444] rounded-lg px-4 py-2.5 text-white focus:outline-none focus:ring-2 focus:ring-[#F8D74B] focus:border-transparent transition duration-200"
                required
              />
            </div>

            {isSignUp && (
              <div>
                <label htmlFor="confirmPassword" className="block text-sm font-medium text-gray-300 mb-1">
                  {t('auth.confirmPassword')}
                </label>
                <input
                  type="password"
                  id="confirmPassword"
                  value={confirmPassword}
                  onChange={(e) => setConfirmPassword(e.target.value)}
                  className="w-full bg-[#333333] border border-[#444444] rounded-lg px-4 py-2.5 text-white focus:outline-none focus:ring-2 focus:ring-[#F8D74B] focus:border-transparent transition duration-200"
                  required
                />
              </div>
            )}

            {error && (
              <div className="bg-red-500/10 border border-red-500/20 rounded-lg p-3">
                <p className="text-red-400 text-sm text-center">{error}</p>
              </div>
            )}

            <button
              type="submit"
              disabled={loading}
              className="w-full bg-[#F8D74B] hover:bg-[#f9df6e] text-black font-medium py-2.5 rounded-lg transition duration-200 flex items-center justify-center disabled:opacity-50 disabled:cursor-not-allowed"
            >
              {loading ? (
                <>
                  <Loader2 size={18} className="animate-spin mr-2" />
                  {isSignUp ? t('auth.creatingAccount') : t('auth.signingIn')}
                </>
              ) : (
                <>{isSignUp ? t('auth.createAccount') : t('auth.signIn')}</>
              )}
            </button>

            <div className="text-center text-sm text-gray-400">
              {isSignUp ? (
                <>
                  {t('auth.alreadyHaveAccount')}{' '}
                  <button
                    type="button"
                    onClick={() => setIsSignUp(false)}
                    className="text-white hover:text-[#f9df6e] transition duration-200"
                  >
                    {t('auth.signIn')}
                  </button>
                </>
              ) : (
                <>
                  {t('auth.dontHaveAccount')}{' '}
                  <button
                    type="button"
                    onClick={() => setIsSignUp(true)}
                    className="text-white hover:text-[#f9df6e] transition duration-200"
                  >
                    {t('auth.createAccount')}
                  </button>
                </>
              )}
            </div>
          </form>
        </div>
      </div>
    </div>
  );
};

export default LoginPage;